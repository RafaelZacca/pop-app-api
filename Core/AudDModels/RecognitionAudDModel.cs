namespace Core.AudDModels
{
    public class RecognitionAudDModel
    {
        public string Status { get; set; }
        public SongAudDModel Result { get; set; }
        public ErrorAudDModel Error { get; set; }
    }
}
