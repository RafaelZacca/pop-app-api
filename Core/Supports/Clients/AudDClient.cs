using Core.AudDModels;
using Core.Supports.Exceptions;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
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
        /// Asks AudD to recognize the recording at <paramref name="audioUrl"/>.
        /// Returns the song, or null when AudD finds no match. Any other outcome throws a
        /// <see cref="RecognitionFailedException"/> whose message is safe to return to the client.
        /// Neither the token nor AudD's response body is ever put in an exception.
        /// </summary>
        public async Task<SongAudDModel> Recognize(string audioUrl, string apiToken)
        {
            var formData = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("return", "spotify"),
                new KeyValuePair<string, string>("url", audioUrl)
            };

            if (!string.IsNullOrWhiteSpace(apiToken))
            {
                formData.Add(new KeyValuePair<string, string>("api_token", apiToken));
            }

            string content;

            try
            {
                using var response = await _httpClient.PostAsync(string.Empty, new FormUrlEncodedContent(formData));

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

        private static RecognitionFailedException Unavailable(string cause)
        {
            return new RecognitionFailedException(
                HttpStatusCode.BadGateway,
                RecognitionFailedException.ServiceUnavailableMessage,
                cause);
        }
    }
}
