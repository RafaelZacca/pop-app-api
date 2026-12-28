using API;
using Core.Supports.Configs;
using Core.Supports.Idempotency;
using Core.Tests.Supports;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.OpenApi;
using Microsoft.OpenApi.Extensions;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.Swagger;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace Core.Tests.API
{
    /// <summary>Builds the Swagger document from the real <c>Startup.ConfigureServices</c>, without a host or database.</summary>
    public class SwaggerDocumentTests
    {
        private static readonly string[] RequestContentTypes = { "application/json", "text/json", "application/*+json" };

        private static OpenApiDocument GetDocument()
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string>
                {
                    [JwtSigningKey.ConfigurationKey] = "local-dev-only-jwt-key-change-me-0123456789",
                    [StartupConfiguration.ConnectionStringKey] = "Server=nowhere,1433;Database=X;User Id=sa;Password=p;",
                    [UpstreamUrls.AudDUrlKey] = "https://api.audd.io/",
                    [UpstreamUrls.LastFMUrlKey] = "http://ws.audioscrobbler.com/2.0/"
                })
                .Build();

            // MVC discovers controllers in the assembly named by the hosting environment.
            var environment = new StubWebHostEnvironment(typeof(Startup).Assembly.GetName().Name);
            var services = new ServiceCollection();
            services.AddSingleton<IWebHostEnvironment>(environment);
            services.AddSingleton<IHostEnvironment>(environment);
            services.AddLogging();
            new Startup(configuration).ConfigureServices(services);

            using var provider = services.BuildServiceProvider();
            return provider.GetRequiredService<ISwaggerProvider>().GetSwagger("v1");
        }

        private static OpenApiSchema GetAuthRequestSchema(OpenApiDocument document)
        {
            var requestBody = document.Paths["/Auth"].Operations[OperationType.Post].RequestBody;
            var reference = requestBody.Content.Values.First().Schema.Reference;
            return document.Components.Schemas[reference.Id];
        }

        [Fact]
        public void AuthPost_EveryContentTypeReferencesAuthRequestModel()
        {
            var document = GetDocument();

            var content = document.Paths["/Auth"].Operations[OperationType.Post].RequestBody.Content;
            Assert.Equal(RequestContentTypes.OrderBy(type => type), content.Keys.OrderBy(type => type));
            Assert.All(content.Values, mediaType => Assert.Equal("AuthRequestModel", mediaType.Schema.Reference.Id));
        }

        [Fact]
        public void AuthRequestModel_HasOnlyRequiredUserNameAndPasswordStrings()
        {
            var schema = GetAuthRequestSchema(GetDocument());

            Assert.Equal(new[] { "password", "userName" }, schema.Properties.Keys.OrderBy(name => name));
            Assert.All(schema.Properties.Values, property => Assert.Equal("string", property.Type));
            Assert.Equal(new[] { "password", "userName" }, schema.Required.OrderBy(name => name));
        }

        [Fact]
        public void Schemas_DoNotIncludeTheStoredUserEntity()
        {
            var document = GetDocument();

            Assert.Equal(new[] { "AuthRequestModel", "ImageModel", "RecognitionRequestModel", "RecognizedSongModel", "SongModel" }, document.Components.Schemas.Keys.OrderBy(name => name));
        }

        [Fact]
        public void Document_DoesNotCloseAnySchemaToExtraProperties()
        {
            var json = GetDocument().SerializeAsJson(OpenApiSpecVersion.OpenApi3_0);

            Assert.DoesNotContain("additionalProperties", json);
        }

        [Fact]
        public void Paths_AreOnlyAuthAndRecognitionsPost()
        {
            var paths = GetDocument().Paths;

            Assert.Equal(new[] { "/Auth", "/Recognitions" }, paths.Keys.OrderBy(path => path));
            Assert.Equal(new[] { OperationType.Post }, paths["/Recognitions"].Operations.Keys);
        }

        [Fact]
        public void RecognitionRequestModel_HasOnlyRequiredBase64String()
        {
            var schema = GetDocument().Components.Schemas["RecognitionRequestModel"];

            var property = Assert.Single(schema.Properties);
            Assert.Equal("base64", property.Key);
            Assert.Equal("string", property.Value.Type);
            Assert.Equal(new[] { "base64" }, schema.Required);
        }

        [Fact]
        public void RecognitionsPost_OkResponseReferencesRecognizedSongModel()
        {
            var content = GetDocument().Paths["/Recognitions"].Operations[OperationType.Post].Responses["200"].Content;

            Assert.NotEmpty(content);
            Assert.Contains("application/json", content.Keys);
            Assert.All(content.Values, mediaType => Assert.Equal("RecognizedSongModel", mediaType.Schema.Reference.Id));
        }

        [Fact]
        public void RecognizedSongModel_HasNoImageAndRecommendationsKeepIt()
        {
            var schemas = GetDocument().Components.Schemas;

            var recognized = schemas["RecognizedSongModel"];
            Assert.Equal(new[] { "artistName", "name", "recommendedSongs" }, recognized.Properties.Keys.OrderBy(name => name));
            var recommendedSongs = recognized.Properties["recommendedSongs"];
            Assert.Equal("array", recommendedSongs.Type);
            Assert.Equal("SongModel", recommendedSongs.Items.Reference.Id);

            Assert.Equal("ImageModel", schemas["SongModel"].Properties["image"].Reference.Id);
            Assert.Equal(new[] { "height", "url", "width" }, schemas["ImageModel"].Properties.Keys.OrderBy(name => name));
        }

        [Fact]
        public void RecognitionsPost_DocumentsTheOptionalIdempotencyKeyHeader()
        {
            var operation = GetDocument().Paths["/Recognitions"].Operations[OperationType.Post];

            var parameter = Assert.Single(operation.Parameters);
            Assert.Equal("Idempotency-Key", parameter.Name);
            Assert.Equal(ParameterLocation.Header, parameter.In);
            Assert.False(parameter.Required);
            Assert.Equal("string", parameter.Schema.Type);
            Assert.Equal(64, parameter.Schema.MaxLength);
            Assert.Equal(IdempotencyKey.Pattern, parameter.Schema.Pattern);
            Assert.Contains("Idempotency-Replayed: true", parameter.Description);
        }

        [Theory]
        [InlineData("400")]
        [InlineData("422")]
        public void RecognitionsPost_DocumentsTheKeyErrorsAsPlainText(string statusCode)
        {
            var response = GetDocument().Paths["/Recognitions"].Operations[OperationType.Post].Responses[statusCode];

            Assert.Contains("Idempotency-Key", response.Description);
            var content = Assert.Single(response.Content);
            Assert.Equal("text/plain", content.Key);
            Assert.Equal("string", content.Value.Schema.Type);
        }

        [Fact]
        public void RecognitionsPost_OkResponseDocumentsTheReplayedHeader()
        {
            var ok = GetDocument().Paths["/Recognitions"].Operations[OperationType.Post].Responses["200"];

            var header = Assert.Single(ok.Headers);
            Assert.Equal("Idempotency-Replayed", header.Key);
            Assert.Equal("string", header.Value.Schema.Type);
        }

        [Fact]
        public void AuthPost_HasNoIdempotencyKeyHeader()
        {
            var operation = GetDocument().Paths["/Auth"].Operations[OperationType.Post];

            Assert.DoesNotContain(operation.Parameters, parameter => parameter.Name == "Idempotency-Key");
            Assert.False(operation.Responses.ContainsKey("422"));
        }
    }
}
