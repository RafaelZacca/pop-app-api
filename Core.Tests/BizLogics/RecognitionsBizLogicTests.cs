using Core.AudDModels;
using Core.BizLogics;
using Core.LastFMModels;
using Core.Supports.Clients;
using Core.Tests.Supports;
using Database.Supports.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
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
    public class RecognitionsBizLogicTests
    {
        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("%%%not-base64")]
        [InlineData("abc")]
        public void IsValidRecording_InvalidInput_ReturnsFalse(string base64)
        {
            Assert.False(RecognitionsBizLogic.IsValidRecording(base64));
        }

        [Fact]
        public void IsValidRecording_Base64Audio_ReturnsTrue()
        {
            Assert.True(RecognitionsBizLogic.IsValidRecording("SUQzAwAAAAAAAHFhLXNhbXBsZQ=="));
        }

        [Theory]
        [InlineData("SUQzAwAAAAAAAHFhLXNhbXBsZQ==")]
        [InlineData("QQ==")]
        [InlineData("QUI=")]
        [InlineData("QUJD")]
        [InlineData("QUJD\r\nREVG\r\n")]
        [InlineData("QUJD REVG Rw==")]
        public void GetDecodedLength_IsAtLeastTheDecodedSizeAndNoMoreThanItsBlockSize(string base64)
        {
            var actual = Convert.FromBase64String(base64).Length;
            var computed = RecognitionsBizLogic.GetDecodedLength(base64);

            // Never too small; without whitespace, never more than the 2 bytes a final block can hold.
            var maximum = base64.Any(char.IsWhiteSpace) ? int.MaxValue : actual + 2;
            Assert.InRange(computed, actual, maximum);
            Assert.True(RecognitionsBizLogic.IsValidRecording(base64));
        }

        [Fact]
        public void GetDecodedLength_PaddedInput_IsExact()
        {
            Assert.Equal(19, RecognitionsBizLogic.GetDecodedLength("SUQzAwAAAAAAAHFhLXNhbXBsZQ=="));
            Assert.Equal(1, RecognitionsBizLogic.GetDecodedLength("QQ=="));
            Assert.Equal(2, RecognitionsBizLogic.GetDecodedLength("QUI="));
        }

        [Theory]
        [InlineData("http://localhost:5080/")]
        [InlineData("http://localhost:5080")]
        [InlineData("http://localhost:5080//")]
        public void BuildAudioUrl_WithOrWithoutTrailingSlash_HasNoDoubleSlash(string apiUrl)
        {
            Assert.Equal("http://localhost:5080/recognitions/7/mp3", RecognitionsBizLogic.BuildAudioUrl(apiUrl, 7));
        }

        private static ImageLastFMModel Image(string size, string text)
        {
            return new ImageLastFMModel { Size = size, Text = text };
        }

        [Fact]
        public void SelectImageUrl_NoImages_ReturnsNull()
        {
            Assert.Null(RecognitionsBizLogic.SelectImageUrl(null));
            Assert.Null(RecognitionsBizLogic.SelectImageUrl(new List<ImageLastFMModel>()));
            Assert.Null(RecognitionsBizLogic.SelectImageUrl(new List<ImageLastFMModel> { Image("large", ""), null }));
        }

        [Fact]
        public void SelectImageUrl_OneImage_ReturnsIt()
        {
            Assert.Equal("s.png", RecognitionsBizLogic.SelectImageUrl(new List<ImageLastFMModel> { Image("small", "s.png") }));
        }

        [Fact]
        public void SelectImageUrl_ThreeImages_PrefersLarge()
        {
            var images = new List<ImageLastFMModel> { Image("small", "s.png"), Image("medium", "m.png"), Image("large", "l.png") };

            Assert.Equal("l.png", RecognitionsBizLogic.SelectImageUrl(images));
        }

        [Fact]
        public void SelectImageUrl_NoLarge_ReturnsLargestAvailable()
        {
            var images = new List<ImageLastFMModel> { Image("extralarge", "xl.png"), Image("small", "s.png"), Image("medium", "m.png") };

            Assert.Equal("xl.png", RecognitionsBizLogic.SelectImageUrl(images));
        }

        private const string SimilarTracksBody = "{\"similartracks\":{\"track\":[" +
            "{\"mbid\":\"none\",\"name\":\"No Images\",\"artist\":{\"name\":\"Queen\"}}," +
            "{\"mbid\":\"one\",\"name\":\"One Image\",\"artist\":{\"name\":\"Queen\"}}," +
            "{\"mbid\":\"three\",\"name\":\"Three Images\",\"artist\":{\"name\":\"Queen\"}}," +
            "{\"mbid\":\"fails\",\"name\":\"Info Fails\",\"artist\":{\"name\":\"Queen\"}}]}}";

        private static HttpResponseMessage RouteLastFM(HttpRequestMessage request)
        {
            var query = HttpUtility.ParseQueryString(request.RequestUri.Query);

            if (query["method"] == "track.getsimilar")
            {
                return StubHttpMessageHandler.Response(HttpStatusCode.OK, SimilarTracksBody);
            }

            switch (query["mbid"])
            {
                case "none":
                    return StubHttpMessageHandler.Response(HttpStatusCode.OK, "{\"track\":{\"album\":{\"image\":[]}}}");
                case "one":
                    return StubHttpMessageHandler.Response(HttpStatusCode.OK, "{\"track\":{\"album\":{\"image\":[{\"#text\":\"only.png\",\"size\":\"small\"}]}}}");
                case "three":
                    return StubHttpMessageHandler.Response(HttpStatusCode.OK, "{\"track\":{\"album\":{\"image\":[{\"#text\":\"s.png\",\"size\":\"small\"},{\"#text\":\"m.png\",\"size\":\"medium\"},{\"#text\":\"l.png\",\"size\":\"large\"}]}}}");
                default:
                    return StubHttpMessageHandler.Response(HttpStatusCode.InternalServerError, "<html>down</html>", "text/html");
            }
        }

        private static RecognitionsBizLogic CreateBizLogic(StubHttpMessageHandler lastFMHandler)
        {
            var configuration = new StubConfiguration(new Dictionary<string, string> { ["Security:LastFMKey"] = "test-key" });
            // No database access happens in these tests; the context is never opened.
            var context = new PopAppContext(new DbContextOptionsBuilder<PopAppContext>().UseSqlServer("Server=unused").Options);
            var audDClient = new AudDClient(new HttpClient(StubHttpMessageHandler.Throwing(new InvalidOperationException("AudD is not called"))));
            var lastFMClient = new LastFMClient(new HttpClient(lastFMHandler) { BaseAddress = new Uri("http://lastfm.test/2.0/") });

            return new RecognitionsBizLogic(configuration, context, audDClient, lastFMClient, NullLogger<RecognitionsBizLogic>.Instance);
        }

        [Fact]
        public async Task GetRecommendedSongs_TracksWithZeroOneOrThreeImagesOrFailedInfo_KeepsEveryTrack()
        {
            var bizLogic = CreateBizLogic(StubHttpMessageHandler.Routing(RouteLastFM));

            var songs = await bizLogic.GetRecommendedSongs(1, new SongAudDModel { Artist = "Queen", Title = "Bohemian Rhapsody" });

            Assert.Collection(songs,
                song => { Assert.Equal("No Images", song.Name); Assert.Null(song.Image.Url); },
                song => { Assert.Equal("One Image", song.Name); Assert.Equal("only.png", song.Image.Url); },
                song => { Assert.Equal("Three Images", song.Name); Assert.Equal("l.png", song.Image.Url); },
                song => { Assert.Equal("Info Fails", song.Name); Assert.Equal("Queen", song.ArtistName); Assert.Null(song.Image.Url); });
        }

        [Fact]
        public async Task GetRecommendedSongs_NullTrackEntry_SkipsItAndKeepsValidTracks()
        {
            var body = "{\"similartracks\":{\"track\":[null,{\"mbid\":\"three\",\"name\":\"Three Images\",\"artist\":{\"name\":\"Queen\"}},null]}}";
            var handler = StubHttpMessageHandler.Routing(request =>
                HttpUtility.ParseQueryString(request.RequestUri.Query)["method"] == "track.getsimilar"
                    ? StubHttpMessageHandler.Response(HttpStatusCode.OK, body)
                    : RouteLastFM(request));
            var bizLogic = CreateBizLogic(handler);

            var songs = await bizLogic.GetRecommendedSongs(1, new SongAudDModel { Artist = "Queen", Title = "Bohemian Rhapsody" });

            var song = Assert.Single(songs);
            Assert.Equal("Three Images", song.Name);
            Assert.Equal("l.png", song.Image.Url);
        }

        [Theory]
        [InlineData("{\"similartracks\":null}")]
        [InlineData("{\"similartracks\":{\"track\":null}}")]
        [InlineData("{\"similartracks\":{\"track\":[null]}}")]
        [InlineData("{\"similartracks\":{\"track\":[]}}")]
        public async Task GetRecommendedSongs_NoUsableTracks_ReturnsEmptyList(string body)
        {
            var bizLogic = CreateBizLogic(StubHttpMessageHandler.Returning(HttpStatusCode.OK, body));

            var songs = await bizLogic.GetRecommendedSongs(1, new SongAudDModel { Artist = "Queen", Title = "Bohemian Rhapsody" });

            Assert.Empty(songs);
        }

        [Fact]
        public async Task GetRecommendedSongs_SimilarTracksFail_ReturnsEmptyList()
        {
            var handler = StubHttpMessageHandler.Returning(HttpStatusCode.InternalServerError, "<html>down</html>", "text/html");
            var bizLogic = CreateBizLogic(handler);

            var songs = await bizLogic.GetRecommendedSongs(1, new SongAudDModel { Artist = "Queen", Title = "Bohemian Rhapsody" });

            Assert.Empty(songs);
        }
    }
}
