using API.Controllers;
using API.Models;
using Core.BizLogics;
using Core.Supports.Clients;
using Core.Supports.Exceptions;
using Core.Supports.Idempotency;
using Core.Tests.Supports;
using Database.Models;
using Database.Supports.Contexts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Primitives;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.Tasks;
using System.Web;
using Xunit;

namespace Core.Tests.API.Controllers
{
    /// <summary>
    /// Plays several requests against one shared <see cref="IdempotencyStore{T}"/>, as the singleton does in the API:
    /// each request gets its own controller, and the AudD stub counts the recognitions.
    /// </summary>
    public class RecognitionsControllerTests
    {
        private const string Recording = "SUQzAwAAAAAAAHFhLXNhbXBsZQ==";
        private const string OtherRecording = "SUQzAwAAAAAAAHFhLXNhbXBsZTI=";
        private const string SuccessBody = "{\"status\":\"success\",\"result\":{\"artist\":\"Queen\",\"title\":\"Bohemian Rhapsody\"}}";
        private const string NoMatchBody = "{\"status\":\"success\",\"result\":null}";
        private const string SimilarTracksBody = "{\"similartracks\":{\"track\":[{\"mbid\":\"m1\",\"name\":\"Killer Queen\",\"artist\":{\"name\":\"Queen\"}}]}}";

        private readonly IdempotencyStore<RecognizedSongModel> _store = new IdempotencyStore<RecognizedSongModel>(TimeSpan.FromMinutes(2), 1000);
        private readonly StubHttpMessageHandler _lastFM = StubHttpMessageHandler.Routing(request =>
            HttpUtility.ParseQueryString(request.RequestUri.Query)["method"] == "track.getsimilar"
                ? StubHttpMessageHandler.Response(HttpStatusCode.OK, SimilarTracksBody)
                : StubHttpMessageHandler.Response(HttpStatusCode.OK, "{\"track\":{}}"));

        private RecognitionsController Create(StubHttpMessageHandler audD, string userId = "1", params string[] keys)
        {
            var configuration = new StubConfiguration(new Dictionary<string, string>
            {
                ["Security:AudDKey"] = "audd-key",
                ["Security:LastFMKey"] = "lastfm-key"
            });
            var context = new PopAppContext(new DbContextOptionsBuilder<PopAppContext>().UseSqlServer("Server=unused").Options);
            var audDClient = new AudDClient(new HttpClient(audD) { BaseAddress = new Uri("http://audd.test/") });
            var lastFMClient = new LastFMClient(new HttpClient(_lastFM) { BaseAddress = new Uri("http://lastfm.test/2.0/") });

            var httpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, userId), new Claim(ClaimTypes.Name, "user" + userId) }, "Test"))
            };
            if (keys.Length > 0)
            {
                httpContext.Request.Headers[IdempotencyKey.HeaderName] = new StringValues(keys);
            }

            return new RecognitionsController(
                new ListLogger<RecognitionsController>(), context, configuration, audDClient, lastFMClient, new ListLogger<RecognitionsBizLogic>(), _store)
            {
                ControllerContext = new ControllerContext { HttpContext = httpContext }
            };
        }

        private static StubHttpMessageHandler Success() => StubHttpMessageHandler.Returning(HttpStatusCode.OK, SuccessBody);

        private static RecognitionRequestModel Body(string base64) => new RecognitionRequestModel { Base64 = base64 };

        private static string Replayed(ControllerBase controller) =>
            controller.Response.Headers.TryGetValue(IdempotencyKey.ReplayedHeaderName, out var value) ? value.ToString() : null;

        private static string Json(IActionResult result) =>
            JsonSerializer.Serialize(Assert.IsType<OkObjectResult>(result).Value, new JsonSerializerOptions(JsonSerializerDefaults.Web));

        private static void AssertPlainError(IActionResult result, HttpStatusCode statusCode, string message)
        {
            var error = Assert.IsType<ObjectResult>(result);
            Assert.Equal((int)statusCode, error.StatusCode);
            Assert.Equal(message, error.Value);
        }

        [Fact]
        public async Task NoKey_EachRequestRecognizes()
        {
            var audD = Success();
            var first = Create(audD);
            var second = Create(audD);

            var firstResult = await first.Recognize(Body(Recording));
            var secondResult = await second.Recognize(Body(Recording));

            Assert.Equal(Json(firstResult), Json(secondResult));
            Assert.Equal(2, audD.RequestUris.Count);
            Assert.Null(Replayed(first));
            Assert.Null(Replayed(second));
            Assert.Equal(0, _store.Count);
        }

        [Fact]
        public async Task Key_RepeatReturnsSameResultWithReplayedHeader()
        {
            var audD = Success();
            var first = Create(audD, "1", "K1");
            var second = Create(audD, "1", "K1");

            var firstResult = await first.Recognize(Body(Recording));
            var secondResult = await second.Recognize(Body(Recording));

            Assert.Contains("Bohemian Rhapsody", Json(firstResult));
            Assert.Equal(Json(firstResult), Json(secondResult));
            Assert.Single(audD.RequestUris);
            Assert.Null(Replayed(first));
            Assert.Equal("true", Replayed(second));
        }

        [Fact]
        public async Task ConcurrentDuplicates_MakeOneAudDCall()
        {
            var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var audD = StubHttpMessageHandler.Gated(gate.Task, HttpStatusCode.OK, SuccessBody);
            var controllers = Enumerable.Range(0, 3).Select(_ => Create(audD, "1", "K2")).ToList();

            var pending = controllers.Select(controller => controller.Recognize(Body(Recording))).ToList();
            Assert.All(pending, request => Assert.False(request.IsCompleted));
            gate.SetResult(true);
            var results = await Task.WhenAll(pending);

            Assert.Single(audD.RequestUris);
            Assert.Single(results.Select(Json).Distinct());
            Assert.Null(Replayed(controllers[0]));
            Assert.Equal("true", Replayed(controllers[1]));
            Assert.Equal("true", Replayed(controllers[2]));
        }

        [Fact]
        public async Task SameKeyOtherUser_RecognizesAgain()
        {
            var audD = Success();
            await Create(audD, "1", "K1").Recognize(Body(Recording));
            var otherUser = Create(audD, "2", "K1");

            var result = await otherUser.Recognize(Body(Recording));

            Assert.IsType<OkObjectResult>(result);
            Assert.Equal(2, audD.RequestUris.Count);
            Assert.Null(Replayed(otherUser));
        }

        [Fact]
        public async Task SameKeyDifferentRecording_Returns422AndKeepsTheFirstResult()
        {
            var audD = Success();
            var firstResult = await Create(audD, "1", "K1").Recognize(Body(Recording));

            var reused = await Create(audD, "1", "K1").Recognize(Body(OtherRecording));

            AssertPlainError(reused, HttpStatusCode.UnprocessableEntity, IdempotencyKeyReusedException.ReusedKeyMessage);
            Assert.Single(audD.RequestUris);

            var again = Create(audD, "1", "K1");
            Assert.Equal(Json(firstResult), Json(await again.Recognize(Body(Recording))));
            Assert.Equal("true", Replayed(again));
            Assert.Single(audD.RequestUris);
        }

        [Theory]
        [InlineData("")]
        [InlineData(" ")]
        [InlineData("a b")]
        [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
        [InlineData("ä")]
        public async Task InvalidKey_Returns400(string key)
        {
            var audD = Success();

            var result = await Create(audD, "1", key).Recognize(Body(Recording));

            AssertPlainError(result, HttpStatusCode.BadRequest, IdempotencyKey.InvalidMessage);
            Assert.Empty(audD.RequestUris);
            Assert.Equal(0, _store.Count);
        }

        [Fact]
        public async Task TwoKeyValues_Returns400()
        {
            var audD = Success();

            var result = await Create(audD, "1", "a", "b").Recognize(Body(Recording));

            AssertPlainError(result, HttpStatusCode.BadRequest, IdempotencyKey.InvalidMessage);
            Assert.Empty(audD.RequestUris);
        }

        [Fact]
        public async Task MaximumLengthKey_IsAccepted()
        {
            var audD = Success();

            var result = await Create(audD, "1", new string('a', 64)).Recognize(Body(Recording));

            Assert.IsType<OkObjectResult>(result);
            Assert.Equal(1, _store.Count);
        }

        [Fact]
        public async Task InvalidKeyAndInvalidRecording_ReturnsKeyError()
        {
            var audD = Success();

            var result = await Create(audD, "1", "a b").Recognize(Body("%%%"));

            AssertPlainError(result, HttpStatusCode.BadRequest, IdempotencyKey.InvalidMessage);
            Assert.Empty(audD.RequestUris);
        }

        [Fact]
        public async Task ValidKeyInvalidRecording_ReturnsRecording400AndStoresNothing()
        {
            var audD = Success();

            var invalid = await Create(audD, "1", "K3").Recognize(Body("%%%"));

            AssertPlainError(invalid, HttpStatusCode.BadRequest, RecognitionFailedException.InvalidRecordingMessage);
            Assert.Equal(0, _store.Count);
            Assert.Empty(audD.RequestUris);

            var valid = Create(audD, "1", "K3");
            Assert.IsType<OkObjectResult>(await valid.Recognize(Body(Recording)));
            Assert.Null(Replayed(valid));
            Assert.Single(audD.RequestUris);
        }

        [Fact]
        public async Task FailedRecognition_IsNotStored()
        {
            var noMatch = StubHttpMessageHandler.Returning(HttpStatusCode.OK, NoMatchBody);

            var first = await Create(noMatch, "1", "K4").Recognize(Body(Recording));
            var retry = Create(noMatch, "1", "K4");
            var second = await retry.Recognize(Body(Recording));

            AssertPlainError(first, HttpStatusCode.NotFound, RecognitionFailedException.NoMatchMessage);
            AssertPlainError(second, HttpStatusCode.NotFound, RecognitionFailedException.NoMatchMessage);
            Assert.Equal(2, noMatch.RequestUris.Count);
            Assert.Null(Replayed(retry));
            Assert.Equal(0, _store.Count);
        }

        [Fact]
        public async Task WaiterOnAFailedRecognition_SharesTheFailureWithTheReplayedHeader()
        {
            var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var audD = StubHttpMessageHandler.Gated(gate.Task, HttpStatusCode.OK, NoMatchBody);
            var first = Create(audD, "1", "K5");
            var waiter = Create(audD, "1", "K5");

            var pending = new[] { first.Recognize(Body(Recording)), waiter.Recognize(Body(Recording)) };
            gate.SetResult(true);
            var results = await Task.WhenAll(pending);

            Assert.All(results, result => AssertPlainError(result, HttpStatusCode.NotFound, RecognitionFailedException.NoMatchMessage));
            Assert.Single(audD.RequestUris);
            Assert.Null(Replayed(first));
            Assert.Equal("true", Replayed(waiter));
        }
    }
}
