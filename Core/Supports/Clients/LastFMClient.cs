using Core.LastFMModels;
using Newtonsoft.Json;
using System;
using System.Net.Http;
using System.Threading.Tasks;

namespace Core.Supports.Clients
{
    public class LastFMClient
    {
        private const string UnexpectedBodyMessage = "Last.fm returned an unexpected response body";

        private readonly HttpClient _httpClient;

        public LastFMClient(HttpClient httpClient)
        {
            _httpClient = httpClient;
        }

        /// <summary>
        /// Gets the tracks Last.fm considers similar to the given one. Throws if Last.fm fails or
        /// answers with anything other than a list of similar tracks; no exception carries the key.
        /// </summary>
        public async Task<SuggestionLastFMModel> GetSimilarTracks(string artist, string title, string apiKey)
        {
            var query = string.Format(
                "?method=track.getsimilar&artist={0}&track={1}&api_key={2}&format=json&limit=10",
                artist.Replace(" ", "+"),
                title.Replace(" ", "+"),
                apiKey
            );

            var result = await Get<SuggestionLastFMModel>(query);

            if (result?.Similartracks?.Track == null)
            {
                throw new InvalidOperationException(UnexpectedBodyMessage);
            }

            return result;
        }

        public async Task<TrackSearchLastFMModel> GetTrackInfo(string mbid, string apiKey)
        {
            var query = string.Format(
                "?format=json&method=track.getInfo&api_key={0}&mbid={1}",
                apiKey,
                mbid
            );

            return await Get<TrackSearchLastFMModel>(query);
        }

        private async Task<T> Get<T>(string query)
        {
            using var response = await _httpClient.GetAsync(query);
            response.EnsureSuccessStatusCode();

            var content = await response.Content.ReadAsStringAsync();

            try
            {
                return JsonConvert.DeserializeObject<T>(content);
            }
            catch (JsonException)
            {
                // The parser's message quotes the body, so it is not passed on.
                throw new InvalidOperationException(UnexpectedBodyMessage);
            }
        }
    }
}
