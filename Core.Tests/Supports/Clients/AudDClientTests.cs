using Core.Supports.Clients;
using Core.Supports.Exceptions;
using Core.Tests.Supports;
using System;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using System.Web;
using Xunit;

namespace Core.Tests.Supports.Clients
{
    public class AudDClientTests
    {
        private const string BaseUrl = "http://audd.test/audd/";
        private const string AudioUrl = "http://localhost:5080/recognitions/7/mp3";
        private const string Canary = "CANARY-audd-token-7f3c";

        private const string SuccessBody = "{\"status\":\"success\",\"result\":{\"artist\":\"Queen\",\"title\":\"Bohemian Rhapsody\",\"album\":\"A Night at the Opera\",\"label\":\"EMI\",\"timecode\":\"00:10\",\"song_link\":\"https://lis.tn/x\"}}";

        private static AudDClient CreateClient(StubHttpMessageHandler handler, TimeSpan? timeout = null)
        {
            var httpClient = new HttpClient(handler)
            {
                BaseAddress = new Uri(BaseUrl),
                Timeout = timeout ?? TimeSpan.FromSeconds(10)
            };
            return new AudDClient(httpClient);
        }

        // AudD error bodies can echo the request parameters, token included.
        private static string ErrorBody(int code)
        {
            return "{\"status\":\"error\",\"error\":{\"error_code\":" + code + ",\"error_message\":\"AudD says: " + Canary + "\"},\"request_params\":{\"api_token\":\"" + Canary + "\"}}";
        }

        private static async Task<RecognitionFailedException> AssertFails(StubHttpMessageHandler handler, HttpStatusCode expectedStatus, string expectedMessage, TimeSpan? timeout = null)
        {
            var client = CreateClient(handler, timeout);

            var ex = await Assert.ThrowsAsync<RecognitionFailedException>(() => client.Recognize(AudioUrl, Canary));

            Assert.Equal(expectedStatus, ex.StatusCode);
            Assert.Equal(expectedMessage, ex.Message);
            Assert.False(string.IsNullOrWhiteSpace(ex.Cause));
            Assert.DoesNotContain(Canary, ex.Message);
            Assert.DoesNotContain(Canary, ex.Cause);
            Assert.DoesNotContain(Canary, ex.ToString());
            return ex;
        }

        [Fact]
        public async Task Recognize_Success_ReturnsSongAndPostsExpectedForm()
        {
            var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, SuccessBody);

            var song = await CreateClient(handler).Recognize(AudioUrl, Canary);

            Assert.Equal("Queen", song.Artist);
            Assert.Equal("Bohemian Rhapsody", song.Title);
            Assert.Equal(new Uri(BaseUrl), Assert.Single(handler.RequestUris));
            var form = HttpUtility.ParseQueryString(handler.RequestBodies[0]);
            Assert.Equal(AudioUrl, form["url"]);
            Assert.Equal("spotify", form["return"]);
            Assert.Equal(Canary, form["api_token"]);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public async Task Recognize_BlankToken_OmitsApiToken(string token)
        {
            var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, SuccessBody);

            await CreateClient(handler).Recognize(AudioUrl, token);

            var form = HttpUtility.ParseQueryString(handler.RequestBodies[0]);
            Assert.Null(form["api_token"]);
            Assert.Equal(AudioUrl, form["url"]);
        }

        [Fact]
        public async Task Recognize_NoMatch_ReturnsNull()
        {
            var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, "{\"status\":\"success\",\"result\":null}");

            Assert.Null(await CreateClient(handler).Recognize(AudioUrl, Canary));
        }

        [Theory]
        [InlineData(300)]
        [InlineData(400)]
        [InlineData(500)]
        public async Task Recognize_UnusableAudioError_Throws422(int code)
        {
            var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, ErrorBody(code));

            var ex = await AssertFails(handler, HttpStatusCode.UnprocessableEntity, RecognitionFailedException.UnprocessableAudioMessage);

            Assert.Contains(code.ToString(), ex.Cause);
        }

        [Theory]
        [InlineData(700)]
        [InlineData(900)]
        [InlineData(901)]
        [InlineData(600)]
        [InlineData(2)]
        [InlineData(99999)]
        public async Task Recognize_OtherAudDError_Throws502(int code)
        {
            var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, ErrorBody(code));

            var ex = await AssertFails(handler, HttpStatusCode.BadGateway, RecognitionFailedException.ServiceUnavailableMessage);

            Assert.Contains(code.ToString(), ex.Cause);
            Assert.DoesNotContain("AudD says", ex.Message);
            Assert.DoesNotContain("AudD says", ex.Cause);
        }

        [Fact]
        public async Task Recognize_ErrorWithoutErrorObject_Throws502()
        {
            var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, "{\"status\":\"error\"}");

            await AssertFails(handler, HttpStatusCode.BadGateway, RecognitionFailedException.ServiceUnavailableMessage);
        }

        [Theory]
        [InlineData(HttpStatusCode.Unauthorized)]
        [InlineData(HttpStatusCode.InternalServerError)]
        [InlineData(HttpStatusCode.Forbidden)]
        public async Task Recognize_NonSuccessStatus_Throws502WithoutBody(HttpStatusCode statusCode)
        {
            var body = "<html><body>upstream failure page " + Canary + "</body></html>";
            var handler = StubHttpMessageHandler.Returning(statusCode, body, "text/html");

            var ex = await AssertFails(handler, HttpStatusCode.BadGateway, RecognitionFailedException.ServiceUnavailableMessage);

            Assert.Contains(((int)statusCode).ToString(), ex.Cause);
            Assert.DoesNotContain("upstream failure page", ex.Message);
            Assert.DoesNotContain("upstream failure page", ex.Cause);
        }

        [Theory]
        [InlineData("<html>not json " + Canary + "</html>")]
        [InlineData("{}")]
        [InlineData("[]")]
        [InlineData("")]
        [InlineData("{\"status\":\"weird\"}")]
        [InlineData("{\"status\":\"success\",\"result\":{\"artist\":\"\",\"title\":\"Bohemian Rhapsody\"}}")]
        [InlineData("{\"status\":\"success\",\"result\":{\"artist\":\"Queen\"}}")]
        public async Task Recognize_UnexpectedBody_Throws502(string body)
        {
            var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, body);

            await AssertFails(handler, HttpStatusCode.BadGateway, RecognitionFailedException.ServiceUnavailableMessage);
        }

        [Fact]
        public async Task Recognize_Unreachable_Throws502()
        {
            var handler = StubHttpMessageHandler.Throwing(new HttpRequestException("Connection refused (audd.test:80)"));

            var ex = await AssertFails(handler, HttpStatusCode.BadGateway, RecognitionFailedException.ServiceUnavailableMessage);

            Assert.Contains("Connection refused", ex.Cause);
        }

        [Fact]
        public async Task Recognize_Timeout_Throws504()
        {
            var handler = StubHttpMessageHandler.NeverResponding();

            var ex = await AssertFails(handler, HttpStatusCode.GatewayTimeout, RecognitionFailedException.ServiceTimeoutMessage, TimeSpan.FromMilliseconds(200));

            Assert.Contains("did not respond", ex.Cause);
        }
    }
}
