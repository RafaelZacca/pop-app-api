using Core.BizLogics;
using Core.Supports.Clients;
using Core.Supports.Exceptions;
using Core.Tests.Supports;
using Database.Models;
using Database.Supports.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using System.Web;
using Xunit;

namespace Core.Tests.BizLogics
{
    public class RecognizeTests
    {
        private const string Recording = "SUQzAwAAAAAAAHFhLXNhbXBsZQ==";
        private const string SuccessBody = "{\"status\":\"success\",\"result\":{\"artist\":\"Queen\",\"title\":\"Bohemian Rhapsody\"}}";
        private const string SimilarTracksBody = "{\"similartracks\":{\"track\":[{\"mbid\":\"m1\",\"name\":\"Killer Queen\",\"artist\":{\"name\":\"Queen\"}}]}}";

        /// <summary>RecognitionsBizLogic with the database calls recorded, to prove the flow never makes them.</summary>
        private class RecordingBizLogic : RecognitionsBizLogic
        {
            public List<RecognitionModel> Inserted { get; } = new List<RecognitionModel>();
            public List<int> Deleted { get; } = new List<int>();

            public RecordingBizLogic(AudDClient audDClient, LastFMClient lastFMClient, ILogger<RecognitionsBizLogic> logger)
                : base(TestConfiguration(), UnopenedContext(), audDClient, lastFMClient, logger)
            {
            }

            private static StubConfiguration TestConfiguration()
            {
                return new StubConfiguration(new Dictionary<string, string>
                {
                    ["Security:AudDKey"] = "audd-key",
                    ["Security:LastFMKey"] = "lastfm-key"
                });
            }

            private static PopAppContext UnopenedContext()
            {
                return new PopAppContext(new DbContextOptionsBuilder<PopAppContext>().UseSqlServer("Server=unused").Options);
            }

            public override Task<RecognitionModel> Insert(RecognitionModel entity, IDbContextTransaction inheritedTransaction = null)
            {
                Inserted.Add(entity);
                return Task.FromResult(new RecognitionModel { Id = 42, Base64 = entity.Base64 });
            }

            public override Task Delete(int id, IDbContextTransaction inheritedTransaction = null)
            {
                Deleted.Add(id);
                return Task.CompletedTask;
            }
        }

        private readonly ListLogger<RecognitionsBizLogic> _logger = new ListLogger<RecognitionsBizLogic>();

        private RecordingBizLogic Create(StubHttpMessageHandler audDHandler, StubHttpMessageHandler lastFMHandler = null)
        {
            lastFMHandler ??= StubHttpMessageHandler.Routing(request =>
                HttpUtility.ParseQueryString(request.RequestUri.Query)["method"] == "track.getsimilar"
                    ? StubHttpMessageHandler.Response(HttpStatusCode.OK, SimilarTracksBody)
                    : StubHttpMessageHandler.Response(HttpStatusCode.OK, "{\"track\":{}}"));

            var audDClient = new AudDClient(new HttpClient(audDHandler) { BaseAddress = new Uri("http://audd.test/") });
            var lastFMClient = new LastFMClient(new HttpClient(lastFMHandler) { BaseAddress = new Uri("http://lastfm.test/2.0/") });
            return new RecordingBizLogic(audDClient, lastFMClient, _logger);
        }

        private List<(LogLevel Level, string Message)> Problems()
        {
            return _logger.Entries.Where(e => e.Level >= LogLevel.Warning).ToList();
        }

        private static void AssertStoredNothing(RecordingBizLogic bizLogic)
        {
            Assert.Empty(bizLogic.Inserted);
            Assert.Empty(bizLogic.Deleted);
        }

        /// <summary>Serializes the way <c>AddControllers()</c> does by default: camelCase, nulls written.</summary>
        private static JsonElement AsApiJson(object value)
        {
            return JsonDocument.Parse(JsonSerializer.Serialize(value, new JsonSerializerOptions(JsonSerializerDefaults.Web))).RootElement;
        }

        [Fact]
        public async Task Success_UploadsTheDecodedRecordingAndStoresNothing()
        {
            var audD = StubHttpMessageHandler.Returning(HttpStatusCode.OK, SuccessBody);
            var bizLogic = Create(audD);

            var song = await bizLogic.Recognize(Recording);

            Assert.Equal("Bohemian Rhapsody", song.Name);
            Assert.Equal("Queen", song.ArtistName);
            Assert.Equal("Killer Queen", Assert.Single(song.RecommendedSongs).Name);
            AssertStoredNothing(bizLogic);
            Assert.Empty(Problems());
            var file = Assert.Single(Assert.Single(audD.RequestParts), part => part.Name == "file");
            Assert.Equal(Convert.FromBase64String(Recording), file.Bytes);
        }

        [Fact]
        public async Task Success_ResponseHasNoTopLevelImage()
        {
            var bizLogic = Create(StubHttpMessageHandler.Returning(HttpStatusCode.OK, SuccessBody));

            var json = AsApiJson(await bizLogic.Recognize(Recording));

            Assert.Equal(new[] { "name", "artistName", "recommendedSongs" }, json.EnumerateObject().Select(property => property.Name));
            Assert.Equal("Bohemian Rhapsody", json.GetProperty("name").GetString());
            Assert.Equal("Queen", json.GetProperty("artistName").GetString());

            var recommended = Assert.Single(json.GetProperty("recommendedSongs").EnumerateArray());
            Assert.Equal("Killer Queen", recommended.GetProperty("name").GetString());
            Assert.Equal("Queen", recommended.GetProperty("artistName").GetString());
            var image = recommended.GetProperty("image");
            Assert.Equal(JsonValueKind.Null, image.GetProperty("url").ValueKind);
            Assert.Equal(200, image.GetProperty("width").GetInt32());
            Assert.Equal(200, image.GetProperty("height").GetInt32());
        }

        [Fact]
        public async Task LastFMFailure_StillSucceedsAndStoresNothing()
        {
            var bizLogic = Create(
                StubHttpMessageHandler.Returning(HttpStatusCode.OK, SuccessBody),
                StubHttpMessageHandler.Returning(HttpStatusCode.InternalServerError, "down", "text/plain"));

            var song = await bizLogic.Recognize(Recording);

            Assert.Empty(song.RecommendedSongs);
            var json = AsApiJson(song);
            Assert.False(json.TryGetProperty("image", out _));
            Assert.Empty(json.GetProperty("recommendedSongs").EnumerateArray());
            AssertStoredNothing(bizLogic);
            var warning = Assert.Single(Problems());
            Assert.Contains("Last.fm recommendations are unavailable", warning.Message);
        }

        [Theory]
        [InlineData("{\"status\":\"success\",\"result\":null}", HttpStatusCode.OK, HttpStatusCode.NotFound)]
        [InlineData("{\"status\":\"error\",\"error\":{\"error_code\":900}}", HttpStatusCode.OK, HttpStatusCode.BadGateway)]
        [InlineData("{\"status\":\"error\",\"error\":{\"error_code\":500}}", HttpStatusCode.OK, HttpStatusCode.UnprocessableEntity)]
        [InlineData("<html>boom</html>", HttpStatusCode.InternalServerError, HttpStatusCode.BadGateway)]
        public async Task RecognitionFailure_StoresNothingAndLogsOnce(string audDBody, HttpStatusCode audDStatus, HttpStatusCode expectedStatus)
        {
            var bizLogic = Create(StubHttpMessageHandler.Returning(audDStatus, audDBody));

            var ex = await Assert.ThrowsAsync<RecognitionFailedException>(() => bizLogic.Recognize(Recording));

            Assert.Equal(expectedStatus, ex.StatusCode);
            AssertStoredNothing(bizLogic);
            var entry = Assert.Single(Problems());
            Assert.Equal(LogLevel.Warning, entry.Level);
            Assert.Contains("Recognition failed", entry.Message);
        }

        [Fact]
        public async Task UnexpectedFailure_StoresNothingAndReturns500()
        {
            var bizLogic = Create(StubHttpMessageHandler.Throwing(new InvalidOperationException("unexpected")));

            var ex = await Assert.ThrowsAsync<RecognitionFailedException>(() => bizLogic.Recognize(Recording));

            Assert.Equal(HttpStatusCode.InternalServerError, ex.StatusCode);
            AssertStoredNothing(bizLogic);
            var entry = Assert.Single(Problems());
            Assert.Equal(LogLevel.Error, entry.Level);
            Assert.Contains("Recognition failed", entry.Message);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("%%%not-base64")]
        public async Task InvalidRecording_StoresNothingAndDoesNotCallAudD(string base64)
        {
            var audD = StubHttpMessageHandler.Returning(HttpStatusCode.OK, SuccessBody);
            var bizLogic = Create(audD);

            var ex = await Assert.ThrowsAsync<RecognitionFailedException>(() => bizLogic.Recognize(base64));

            Assert.Equal(HttpStatusCode.BadRequest, ex.StatusCode);
            AssertStoredNothing(bizLogic);
            Assert.Empty(audD.RequestUris);
        }
    }
}
