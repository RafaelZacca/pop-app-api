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
using System.Threading.Tasks;
using System.Web;
using Xunit;

namespace Core.Tests.BizLogics
{
    public class InsertAndRecognizeTests
    {
        private const int StoredId = 42;
        private const string Recording = "SUQzAwAAAAAAAHFhLXNhbXBsZQ==";
        private const string SuccessBody = "{\"status\":\"success\",\"result\":{\"artist\":\"Queen\",\"title\":\"Bohemian Rhapsody\"}}";
        private const string SimilarTracksBody = "{\"similartracks\":{\"track\":[{\"mbid\":\"m1\",\"name\":\"Killer Queen\",\"artist\":{\"name\":\"Queen\"}}]}}";

        /// <summary>RecognitionsBizLogic with the database calls replaced by in-memory records.</summary>
        private class RecordingBizLogic : RecognitionsBizLogic
        {
            public List<RecognitionModel> Inserted { get; } = new List<RecognitionModel>();
            public List<int> Deleted { get; } = new List<int>();
            public bool FailDelete { get; set; }

            public RecordingBizLogic(AudDClient audDClient, LastFMClient lastFMClient, ILogger<RecognitionsBizLogic> logger)
                : base(TestConfiguration(), UnopenedContext(), audDClient, lastFMClient, logger)
            {
            }

            private static StubConfiguration TestConfiguration()
            {
                return new StubConfiguration(new Dictionary<string, string>
                {
                    ["Api:Url"] = "http://localhost:5080/",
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
                return Task.FromResult(new RecognitionModel { Id = StoredId, Base64 = entity.Base64 });
            }

            public override Task Delete(int id, IDbContextTransaction inheritedTransaction = null)
            {
                Deleted.Add(id);
                return FailDelete ? Task.FromException(new InvalidOperationException("database is down")) : Task.CompletedTask;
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

        [Fact]
        public async Task Success_StoresOnceAndKeepsTheRecording()
        {
            var audD = StubHttpMessageHandler.Returning(HttpStatusCode.OK, SuccessBody);
            var bizLogic = Create(audD);

            var song = await bizLogic.InsertAndRecognize(new RecognitionModel { Base64 = Recording });

            Assert.Equal("Bohemian Rhapsody", song.Name);
            Assert.Equal("Killer Queen", Assert.Single(song.RecommendedSongs).Name);
            Assert.Equal(Recording, Assert.Single(bizLogic.Inserted).Base64);
            Assert.Empty(bizLogic.Deleted);
            Assert.Empty(Problems());
            Assert.Equal("http://localhost:5080/recognitions/42/mp3", HttpUtility.ParseQueryString(audD.RequestBodies[0])["url"]);
        }

        [Fact]
        public async Task LastFMFailure_StillSucceedsAndKeepsTheRecording()
        {
            var bizLogic = Create(
                StubHttpMessageHandler.Returning(HttpStatusCode.OK, SuccessBody),
                StubHttpMessageHandler.Returning(HttpStatusCode.InternalServerError, "down", "text/plain"));

            var song = await bizLogic.InsertAndRecognize(new RecognitionModel { Base64 = Recording });

            Assert.Empty(song.RecommendedSongs);
            Assert.Empty(bizLogic.Deleted);
            var warning = Assert.Single(Problems());
            Assert.Contains("Recognition 42", warning.Message);
        }

        [Theory]
        [InlineData("{\"status\":\"success\",\"result\":null}", HttpStatusCode.OK, HttpStatusCode.NotFound)]
        [InlineData("{\"status\":\"error\",\"error\":{\"error_code\":900}}", HttpStatusCode.OK, HttpStatusCode.BadGateway)]
        [InlineData("{\"status\":\"error\",\"error\":{\"error_code\":500}}", HttpStatusCode.OK, HttpStatusCode.UnprocessableEntity)]
        [InlineData("<html>boom</html>", HttpStatusCode.InternalServerError, HttpStatusCode.BadGateway)]
        public async Task RecognitionFailure_DeletesTheRecordingAndLogsOnce(string audDBody, HttpStatusCode audDStatus, HttpStatusCode expectedStatus)
        {
            var bizLogic = Create(StubHttpMessageHandler.Returning(audDStatus, audDBody));

            var ex = await Assert.ThrowsAsync<RecognitionFailedException>(() => bizLogic.InsertAndRecognize(new RecognitionModel { Base64 = Recording }));

            Assert.Equal(expectedStatus, ex.StatusCode);
            Assert.Single(bizLogic.Inserted);
            Assert.Equal(new[] { StoredId }, bizLogic.Deleted);
            var entry = Assert.Single(Problems());
            Assert.Equal(LogLevel.Warning, entry.Level);
            Assert.Contains("Recognition 42 failed", entry.Message);
        }

        [Fact]
        public async Task UnexpectedFailure_DeletesTheRecordingAndReturns500()
        {
            var bizLogic = Create(StubHttpMessageHandler.Throwing(new InvalidOperationException("unexpected")));

            var ex = await Assert.ThrowsAsync<RecognitionFailedException>(() => bizLogic.InsertAndRecognize(new RecognitionModel { Base64 = Recording }));

            Assert.Equal(HttpStatusCode.InternalServerError, ex.StatusCode);
            Assert.Equal(new[] { StoredId }, bizLogic.Deleted);
            Assert.Equal(LogLevel.Error, Assert.Single(Problems()).Level);
        }

        [Fact]
        public async Task FailedDelete_IsLoggedAndTheOriginalErrorIsReturned()
        {
            var bizLogic = Create(StubHttpMessageHandler.Returning(HttpStatusCode.OK, "{\"status\":\"error\",\"error\":{\"error_code\":900}}"));
            bizLogic.FailDelete = true;

            var ex = await Assert.ThrowsAsync<RecognitionFailedException>(() => bizLogic.InsertAndRecognize(new RecognitionModel { Base64 = Recording }));

            Assert.Equal(HttpStatusCode.BadGateway, ex.StatusCode);
            Assert.Equal(new[] { StoredId }, bizLogic.Deleted);
            Assert.Collection(Problems(),
                e => Assert.Equal(LogLevel.Warning, e.Level),
                e => { Assert.Equal(LogLevel.Error, e.Level); Assert.Contains("could not be deleted", e.Message); });
        }

        [Fact]
        public async Task ClientSuppliedId_IsIgnored()
        {
            var bizLogic = Create(StubHttpMessageHandler.Returning(HttpStatusCode.OK, SuccessBody));

            await bizLogic.InsertAndRecognize(new RecognitionModel { Id = 5, Base64 = Recording });

            var inserted = Assert.Single(bizLogic.Inserted);
            Assert.Equal(0, inserted.Id);
            Assert.Equal(Recording, inserted.Base64);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("%%%not-base64")]
        public async Task InvalidRecording_StoresNothingAndDoesNotCallAudD(string base64)
        {
            var audD = StubHttpMessageHandler.Returning(HttpStatusCode.OK, SuccessBody);
            var bizLogic = Create(audD);

            var ex = await Assert.ThrowsAsync<RecognitionFailedException>(() => bizLogic.InsertAndRecognize(new RecognitionModel { Base64 = base64 }));

            Assert.Equal(HttpStatusCode.BadRequest, ex.StatusCode);
            Assert.Empty(bizLogic.Inserted);
            Assert.Empty(bizLogic.Deleted);
            Assert.Empty(audD.RequestUris);
        }
    }
}
