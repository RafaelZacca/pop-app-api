using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace API.Supports.Filters
{
    /// <summary>
    /// Swashbuckle marks every generated object schema <c>additionalProperties: false</c>, but the API ignores unknown
    /// JSON fields, so the schemas are left open instead (the OpenAPI default, which is omitted from the document).
    /// Dictionaries already describe their values in <c>AdditionalProperties</c> and are left alone.
    /// </summary>
    public class AllowAdditionalPropertiesSchemaFilter : ISchemaFilter
    {
        public void Apply(OpenApiSchema schema, SchemaFilterContext context)
        {
            if (schema.Type == "object" && schema.AdditionalProperties == null)
            {
                schema.AdditionalPropertiesAllowed = true;
            }
        }
    }
}
