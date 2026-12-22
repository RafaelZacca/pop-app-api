using System.ComponentModel.DataAnnotations;

namespace API.Models
{
    /// <summary>
    /// Request body of <c>POST /auth</c>. The id of a user is assigned by the database, so the body only carries
    /// the credentials. <c>[Required]</c> documents both fields as required in Swagger and turns a missing, null or
    /// blank value into a validation 400 that names the field.
    /// </summary>
    public class AuthRequestModel
    {
        [Required]
        public string UserName { get; set; }

        [Required]
        public string Password { get; set; }
    }
}
