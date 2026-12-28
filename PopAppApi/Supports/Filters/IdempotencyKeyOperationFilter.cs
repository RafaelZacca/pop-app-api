using API.Controllers;
using Core.Supports.Configs;
using Core.Supports.Idempotency;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;
using System.Collections.Generic;

namespace API.Supports.Filters
{
    /// <summary>
    /// Documents the optional Idempotency-Key header of <c>POST /recognitions</c>, its 400 and 422 cases and the
    /// Idempotency-Replayed response header. The action reads the header itself (to reject several values), so
    /// Swashbuckle cannot infer it from a parameter.
    /// </summary>
    public class IdempotencyKeyOperationFilter : IOperationFilter
    {
        public void Apply(OpenApiOperation operation, OperationFilterContext context)
        {
            if (context.MethodInfo.DeclaringType != typeof(RecognitionsController) || context.MethodInfo.Name != nameof(RecognitionsController.Recognize))
            {
                return;
            }

            operation.Parameters ??= new List<OpenApiParameter>();
            operation.Parameters.Add(new OpenApiParameter
            {
                Name = IdempotencyKey.HeaderName,
                In = ParameterLocation.Header,
                Required = false,
                Description = "Optional. When the same user repeats the same key and recording within the configured time " +
                    $"({IdempotencySettings.DefaultTtlSeconds / 60} minutes by default), the first 200 response is returned with " +
                    $"`{IdempotencyKey.ReplayedHeaderName}: true` and no new recognition is made. A request that arrives while the " +
                    "first is still running waits for its result. Failures are not kept.",
                Schema = new OpenApiSchema { Type = "string", MaxLength = IdempotencyKey.MaxLength, Pattern = IdempotencyKey.Pattern }
            });

            operation.Responses["400"] = PlainText("Missing or invalid base64 recording, or an invalid Idempotency-Key header (plain text).");
            operation.Responses["422"] = PlainText("The recording could not be processed, or the Idempotency-Key was already used with a different recording (plain text).");

            if (operation.Responses.TryGetValue("200", out var ok))
            {
                ok.Headers ??= new Dictionary<string, OpenApiHeader>();
                ok.Headers[IdempotencyKey.ReplayedHeaderName] = new OpenApiHeader
                {
                    Description = "`true` when the response is the result of an earlier request with the same Idempotency-Key; absent otherwise.",
                    Schema = new OpenApiSchema { Type = "string" }
                };
            }
        }

        private static OpenApiResponse PlainText(string description) => new OpenApiResponse
        {
            Description = description,
            Content = new Dictionary<string, OpenApiMediaType>
            {
                ["text/plain"] = new OpenApiMediaType { Schema = new OpenApiSchema { Type = "string" } }
            }
        };
    }
}
