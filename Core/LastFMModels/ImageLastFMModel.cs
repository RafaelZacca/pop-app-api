using Newtonsoft.Json;

namespace Core.LastFMModels
{
    public class ImageLastFMModel
    {
        [JsonProperty("#text")]
        public string Text {get;set;}

        [JsonProperty("size")]
        public string Size { get; set; }
    }
}
