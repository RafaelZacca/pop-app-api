using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace API.Models
{
    /// <summary>
    /// Request body of <c>POST /recognitions</c>. The id of the stored recognition is assigned by the database,
    /// so the body only carries the recording.
    /// </summary>
    public class RecognitionRequestModel
    {
        /// <summary>
        /// The recording, base64-encoded. <c>[Required]</c> documents the field as required in Swagger;
        /// <c>[ValidateNever]</c> skips model validation so a missing or invalid value still gets the plain-text
        /// 400 from <c>RecognitionsBizLogic</c> instead of the ProblemDetails 400 of <c>[ApiController]</c>.
        /// </summary>
        [Required]
        [ValidateNever]
        public string Base64 { get; set; }
    }
}
