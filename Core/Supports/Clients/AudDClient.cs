using Core.AudDModels;
using Core.Supports.Exceptions;
using Newtonsoft.Json;
using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;

namespace Core.Supports.Clients
{
    public class AudDClient
    {
        // AudD error codes that mean the recording itself can't be used: fingerprinting error
        // (usually too short), file too large, invalid audio file.
        public static readonly int[] UnprocessableAudioErrorCodes = { 300, 400, 500 };

        private const string SuccessStatus = "success";
        private const string ErrorStatus = "error";
        private const string UnexpectedBodyCause = "AudD returned an unexpected response body";

        private readonly HttpClient _httpClient;

        public AudDClient(HttpClient httpClient)
        {
            _httpClient = httpClient;
        }

        /// <summary>
        /// Uploads the <paramref name="audio"/> recording to AudD (multipart/form-data, "file" part)
        /// and asks it to recognize the song.
        /// Returns the song, or null when AudD finds no match. Any other outcome throws a
        /// <see cref="RecognitionFailedException"/> whose message is safe to return to the client.
        /// Neither the token nor AudD's response body is ever put in an exception.
        /// </summary>
        public async Task<SongAudDModel> Recognize(byte[] audio, string apiToken)
        {
            var file = new ByteArrayContent(audio);
            file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");

            using var formData = new MultipartFormDataContent
            {
                FormField("return", new StringContent("spotify")),
                // No extension: the app records .mp3 or .caf depending on the platform, and AudD detects the format.
                FormField("file", file, "recording")
            };

            if (!string.IsNullOrWhiteSpace(apiToken))
            {
                formData.Add(FormField("api_token", new StringContent(apiToken)));
            }

            string content;

            try
            {
                using var response = await _httpClient.PostAsync(string.Empty, formData);

                if (!response.IsSuccessStatusCode)
                {
                    throw Unavailable($"AudD returned HTTP {(int)response.StatusCode}");
                }

                content = await response.Content.ReadAsStringAsync();
            }
            catch (HttpRequestException ex)
            {
                throw Unavailable($"AudD request failed: {ex.Message}");
            }
            catch (TaskCanceledException)
            {
                throw new RecognitionFailedException(
                    HttpStatusCode.GatewayTimeout,
                    RecognitionFailedException.ServiceTimeoutMessage,
                    $"AudD did not respond within {_httpClient.Timeout.TotalSeconds} s");
            }

            RecognitionAudDModel result;

            try
            {
                result = JsonConvert.DeserializeObject<RecognitionAudDModel>(content);
            }
            catch (JsonException)
            {
                throw Unavailable(UnexpectedBodyCause);
            }

            if (result?.Status == ErrorStatus)
            {
                if (result.Error == null)
                {
                    throw Unavailable("AudD returned an error without an error code");
                }

                var cause = $"AudD returned error code {result.Error.ErrorCode}";

                if (UnprocessableAudioErrorCodes.Contains(result.Error.ErrorCode))
                {
                    throw new RecognitionFailedException(
                        HttpStatusCode.UnprocessableEntity,
                        RecognitionFailedException.UnprocessableAudioMessage,
                        cause);
                }

                throw Unavailable(cause);
            }

            if (result?.Status != SuccessStatus)
            {
                throw Unavailable(UnexpectedBodyCause);
            }

            if (result.Result == null)
            {
                return null;
            }

            if (string.IsNullOrWhiteSpace(result.Result.Artist) || string.IsNullOrWhiteSpace(result.Result.Title))
            {
                throw Unavailable(UnexpectedBodyCause);
            }

            return result.Result;
        }

        // Quoted name and file name, as curl -F writes them. MultipartFormDataContent.Add(content, name, fileName)
        // would leave them unquoted and add a filename* parameter.
        private static HttpContent FormField(string name, HttpContent content, string fileName = null)
        {
            content.Headers.ContentDisposition = new ContentDispositionHeaderValue("form-data")
            {
                Name = $"\"{name}\"",
                FileName = fileName == null ? null : $"\"{fileName}\""
            };

            if (fileName == null)
            {
                // Plain form fields go without a content type, as curl sends them.
                content.Headers.ContentType = null;
            }

            return content;
        }

        private static RecognitionFailedException Unavailable(string cause)
        {
            return new RecognitionFailedException(
                HttpStatusCode.BadGateway,
                RecognitionFailedException.ServiceUnavailableMessage,
                cause);
        }
    }
}
