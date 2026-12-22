using Newtonsoft.Json;

namespace Core.AudDModels
{
    public class ErrorAudDModel
    {
        [JsonProperty("error_code")]
        public int ErrorCode { get; set; }

        [JsonProperty("error_message")]
        public string ErrorMessage { get; set; }
    }
}
