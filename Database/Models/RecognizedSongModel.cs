using System.Collections.Generic;

namespace Database.Models
{
    /// <summary>Response body of <c>POST /recognitions</c>: the recognized song and the songs recommended for it.</summary>
    public class RecognizedSongModel
    {
        public string Name { get; set; }
        public string ArtistName { get; set; }
        public IEnumerable<SongModel> RecommendedSongs { get; set; }
    }
}
