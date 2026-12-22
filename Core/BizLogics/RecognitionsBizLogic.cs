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
        /// Stores the recording, asks AudD to recognize it and Last.fm for similar tracks.
        /// The recording is committed before AudD is called, because AudD downloads it through
        /// GET /recognitions/{id}/mp3 on a separate request. If recognition fails, the failure is
        /// logged once with its cause and the stored recording is deleted. Every failure surfaces
        /// as a <see cref="RecognitionFailedException"/>.
        /// </summary>
        public async Task<SongModel> InsertAndRecognize(RecognitionModel entity)
        {
            if (!IsValidRecording(entity?.Base64))
            {
                _logger.LogWarning("Recognition rejected: the request has no valid base64 recording.");
                throw new RecognitionFailedException(HttpStatusCode.BadRequest, RecognitionFailedException.InvalidRecordingMessage, "Invalid base64 recording");
            }

            //Save recognition in database (own transaction, committed).
            //Only the recording is taken from the request: the id is always assigned by the database.
            var recognition = await Insert(new RecognitionModel { Base64 = entity.Base64 });

            try
            {
                //Send song and try to recognize it
                var audioUrl = BuildAudioUrl(Configuration["Api:Url"], recognition.Id);
                var audDSong = await _audDClient.Recognize(audioUrl, Configuration["Security:AudDKey"]);

                if (audDSong == null)
                {
                    throw new RecognitionFailedException(HttpStatusCode.NotFound, RecognitionFailedException.NoMatchMessage, "AudD found no match");
                }

                //Use song data to get recommendations
                var recommendedSongs = await GetRecommendedSongs(recognition.Id, audDSong);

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
                _logger.LogWarning("Recognition {RecognitionId} failed: {Cause}", recognition.Id, ex.Cause);
                await DeleteRecognition(recognition.Id);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Recognition {RecognitionId} failed unexpectedly", recognition.Id);
                await DeleteRecognition(recognition.Id);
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

        // The URL AudD downloads the recording from. Api:Url may or may not end with a slash.
        public static string BuildAudioUrl(string apiUrl, int id)
        {
            return $"{apiUrl?.TrimEnd('/')}/recognitions/{id}/mp3";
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
        internal async Task<List<SongModel>> GetRecommendedSongs(int recognitionId, SongAudDModel song)
        {
            var recommendedSongs = new List<SongModel>();
            SuggestionLastFMModel lastFMResult;

            try
            {
                lastFMResult = await _lastFMClient.GetSimilarTracks(song.Artist, song.Title, Configuration["Security:LastFMKey"]);
            }
            catch (Exception ex)
            {
                _logger.LogWarning("Recognition {RecognitionId}: Last.fm recommendations are unavailable ({Cause}); returning none.", recognitionId, ex.Message);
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

        // A failed delete is logged but never replaces the original failure.
        private async Task DeleteRecognition(int id)
        {
            try
            {
                await Delete(id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Recognition {RecognitionId}: the stored recording could not be deleted", id);
            }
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
