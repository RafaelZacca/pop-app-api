using Core.Supports.Clients;
using Core.Tests.Supports;
using System;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using System.Web;
using Xunit;

namespace Core.Tests.Supports.Clients
{
    public class LastFMClientTests
    {
        private const string BaseUrl = "http://lastfm.test/2.0/";
        private const string Canary = "CANARY-lastfm-key-9b1e";

        private const string SimilarTracksBody = "{\"similartracks\":{\"track\":[" +
            "{\"mbid\":\"m1\",\"name\":\"Killer Queen\",\"artist\":{\"name\":\"Queen\"}}," +
            "{\"mbid\":\"m2\",\"name\":\"Somebody to Love\",\"artist\":{\"name\":\"Queen\"}}]}}";

        private static LastFMClient CreateClient(StubHttpMessageHandler handler)
        {
            var httpClient = new HttpClient(handler) { BaseAddress = new Uri(BaseUrl) };
            return new LastFMClient(httpClient);
        }

        [Fact]
        public async Task GetSimilarTracks_Success_ParsesTracksAndSendsExpectedQuery()
        {
            var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, SimilarTracksBody);

            var result = await CreateClient(handler).GetSimilarTracks("Queen", "Bohemian Rhapsody", Canary);

            Assert.Equal(2, result.Similartracks.Track.Count);
            Assert.Equal("Killer Queen", result.Similartracks.Track[0].Name);
            Assert.Equal("Queen", result.Similartracks.Track[0].Artist.Name);

            var uri = Assert.Single(handler.RequestUris);
            Assert.Equal("/2.0/", uri.AbsolutePath);
            var query = HttpUtility.ParseQueryString(uri.Query);
            Assert.Equal("track.getsimilar", query["method"]);
            Assert.Equal("Queen", query["artist"]);
            Assert.Equal("Bohemian Rhapsody", query["track"]);
            Assert.Equal(Canary, query["api_key"]);
            Assert.Equal("json", query["format"]);
        }

        [Theory]
        [InlineData(HttpStatusCode.InternalServerError, "<html>error " + Canary + "</html>")]
        [InlineData(HttpStatusCode.OK, "<html>not json " + Canary + "</html>")]
        [InlineData(HttpStatusCode.OK, "{\"error\":10,\"message\":\"Invalid API key - " + Canary + "\"}")]
        [InlineData(HttpStatusCode.OK, "{}")]
        public async Task GetSimilarTracks_Failure_ThrowsWithoutKeyOrBody(HttpStatusCode statusCode, string body)
        {
            var handler = StubHttpMessageHandler.Returning(statusCode, body);

            var ex = await Assert.ThrowsAnyAsync<Exception>(() => CreateClient(handler).GetSimilarTracks("Queen", "Bohemian Rhapsody", Canary));

            Assert.DoesNotContain(Canary, ex.ToString());
        }

        [Theory]
        [InlineData("<html>not json " + Canary + "</html>")]
        [InlineData("{\"similartracks\":")]
        public async Task GetSimilarTracks_UnparsableBody_ThrowsGenericUnexpectedBodyError(string body)
        {
            var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, body);

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => CreateClient(handler).GetSimilarTracks("Queen", "Bohemian Rhapsody", Canary));

            Assert.Equal("Last.fm returned an unexpected response body", ex.Message);
            Assert.Null(ex.InnerException);
        }

        [Fact]
        public async Task GetTrackInfo_UnparsableBody_ThrowsGenericUnexpectedBodyError()
        {
            var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, "<html>not json</html>");

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => CreateClient(handler).GetTrackInfo("m1", Canary));

            Assert.Equal("Last.fm returned an unexpected response body", ex.Message);
        }

        [Fact]
        public async Task GetSimilarTracks_Unreachable_Throws()
        {
            var handler = StubHttpMessageHandler.Throwing(new HttpRequestException("Connection refused (lastfm.test:80)"));

            await Assert.ThrowsAsync<HttpRequestException>(() => CreateClient(handler).GetSimilarTracks("Queen", "Bohemian Rhapsody", Canary));
        }

        [Fact]
        public async Task GetTrackInfo_Success_ParsesAlbumImages()
        {
            var body = "{\"track\":{\"name\":\"Killer Queen\",\"album\":{\"image\":[{\"#text\":\"s.png\"},{\"#text\":\"m.png\"},{\"#text\":\"l.png\"}]}}}";
            var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, body);

            var result = await CreateClient(handler).GetTrackInfo("m1", Canary);

            Assert.Equal("l.png", result.Track.Album.Image[2].Text);
            var query = HttpUtility.ParseQueryString(Assert.Single(handler.RequestUris).Query);
            Assert.Equal("track.getInfo", query["method"]);
            Assert.Equal("m1", query["mbid"]);
        }
    }
}
