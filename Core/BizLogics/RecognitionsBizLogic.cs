using Core.AudDModels;
using Core.LastFMModels;
using Core.Supports.Bases;
using Core.Supports.Clients;
using Core.Supports.Exceptions;
using Database.Models;
using Database.Repositories;
using Database.Supports.Contexts;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading.Tasks;

namespace Core.BizLogics
{
    public class RecognitionsBizLogic : BaseBizLogic<RecognitionsRepository, RecognitionModel>
    {
        private const string UnexpectedErrorMessage = "Something wrong happened in our servers, please try again or contact an administrator";

        private readonly AudDClient _audDClient;
        private readonly LastFMClient _lastFMClient;
        private readonly ILogger<RecognitionsBizLogic> _logger;

        public RecognitionsBizLogic(IConfiguration configuration, PopAppContext context, AudDClient audDClient, LastFMClient lastFMClient, ILogger<RecognitionsBizLogic> logger) : base(configuration)
        {
            Repository = new RecognitionsRepository(context);
            _audDClient = audDClient;
            _lastFMClient = lastFMClient;
            _logger = logger;
        }

        /// <summary>
        /// Uploads the recording to AudD to recognize it and asks Last.fm for similar tracks.
        /// The recording travels only in the request to AudD: it is never stored or served by the API.
        /// If recognition fails, the failure is logged once with its cause. Every failure surfaces
        /// as a <see cref="RecognitionFailedException"/>.
        /// </summary>
        public async Task<SongModel> Recognize(string base64)
        {
            if (!IsValidRecording(base64))
            {
                _logger.LogWarning("Recognition rejected: the request has no valid base64 recording.");
                throw new RecognitionFailedException(HttpStatusCode.BadRequest, RecognitionFailedException.InvalidRecordingMessage, "Invalid base64 recording");
            }

            var audio = Convert.FromBase64String(base64);

            try
            {
                //Send song and try to recognize it
                var audDSong = await _audDClient.Recognize(audio, Configuration["Security:AudDKey"]);

                if (audDSong == null)
                {
                    throw new RecognitionFailedException(HttpStatusCode.NotFound, RecognitionFailedException.NoMatchMessage, "AudD found no match");
                }

                //Use song data to get recommendations
                var recommendedSongs = await GetRecommendedSongs(audDSong);

                //Build response
                var song = new SongModel()
                {
                    Name = audDSong.Title,
                    ArtistName = audDSong.Artist,
                    RecommendedSongs = recommendedSongs
                };

                return song;
            }
            catch (RecognitionFailedException ex)
            {
                _logger.LogWarning("Recognition failed: {Cause}", ex.Cause);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Recognition failed unexpectedly");
                throw new RecognitionFailedException(HttpStatusCode.InternalServerError, UnexpectedErrorMessage, ex.Message);
            }
        }

        public static bool IsValidRecording(string base64)
        {
            if (string.IsNullOrWhiteSpace(base64))
            {
                return false;
            }

            var decodedLength = GetDecodedLength(base64);

            return decodedLength > 0 && Convert.TryFromBase64String(base64, new byte[decodedLength], out _);
        }

        // Upper bound of the decoded size: 3 bytes per 4 characters, minus the '=' padding.
        // Whitespace (which the decoder skips) can only make it larger, never too small.
        internal static int GetDecodedLength(string base64)
        {
            var trimmed = base64.TrimEnd();
            var padding = trimmed.EndsWith("==") ? 2 : trimmed.EndsWith("=") ? 1 : 0;

            return base64.Length / 4 * 3 - padding;
        }

        // Last.fm image sizes, smallest first.
        private static readonly string[] LastFMImageSizes = { "small", "medium", "large", "extralarge", "mega" };

        /// <summary>
        /// Picks the album image for a recommended track: the "large" one when present, otherwise
        /// the largest available, or null when the track has no usable image.
        /// </summary>
        public static string SelectImageUrl(IList<ImageLastFMModel> images)
        {
            var available = images?
                .Select((image, position) => new { image, position })
                .Where(x => !string.IsNullOrWhiteSpace(x.image?.Text))
                .ToList();

            if (available == null || available.Count == 0)
            {
                return null;
            }

            var large = available.FirstOrDefault(x => x.image.Size == "large");
            if (large != null)
            {
                return large.image.Text;
            }

            return available
                .OrderBy(x => Array.IndexOf(LastFMImageSizes, x.image.Size))
                .ThenBy(x => x.position)
                .Last()
                .image.Text;
        }

        // A failed getInfo keeps the track without an image, as the mobile app shows a placeholder for it.
        internal async Task<List<SongModel>> GetRecommendedSongs(SongAudDModel song)
        {
            var recommendedSongs = new List<SongModel>();
            SuggestionLastFMModel lastFMResult;

            try
            {
                lastFMResult = await _lastFMClient.GetSimilarTracks(song.Artist, song.Title, Configuration["Security:LastFMKey"]);
            }
            catch (Exception ex)
            {
                _logger.LogWarning("Last.fm recommendations are unavailable ({Cause}); returning none.", ex.Message);
                return recommendedSongs;
            }

            // Last.fm can return null entries in the list; they carry nothing to recommend.
            foreach (var track in lastFMResult.Similartracks.Track.Where(t => t != null))
            {
                TrackSearchLastFMModel trackResult = null;
                try
                {
                    trackResult = await _lastFMClient.GetTrackInfo(track.Mbid, Configuration["Security:LastFMKey"]);
                }
                catch { }
                recommendedSongs.Add(new SongModel()
                {
                    ArtistName = track.Artist?.Name,
                    Name = track.Name,
                    Image = new ImageModel() { Url = SelectImageUrl(trackResult?.Track?.Album?.Image), Height = 200, Width = 200 }
                });

            }

            return recommendedSongs;
        }

        public async Task<byte[]> GetRecognitionBytes(int id, IDbContextTransaction inheritedTransaction = null)
        {
            var dbContextTransaction = inheritedTransaction ?? Repository.Context.Database.BeginTransaction();

            try
            {
                var recognition = await base.Get(id, dbContextTransaction);

                if (recognition == null)
                {
                    if (inheritedTransaction == null)
                    {
                        dbContextTransaction.Commit();
                    }

                    return null;
                }

                byte[] bytes = Convert.FromBase64String(recognition.Base64);

                if (inheritedTransaction == null)
                {
                    dbContextTransaction.Commit();
                }

                return bytes;
            }
            catch
            {
                if (inheritedTransaction == null)
                {
                    dbContextTransaction.Rollback();
                }
                throw;
            }
        }
    }
}
