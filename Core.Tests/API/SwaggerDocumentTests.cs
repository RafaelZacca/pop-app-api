using API;
using Core.Supports.Configs;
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

            Assert.Equal(new[] { "AuthRequestModel", "RecognitionRequestModel" }, document.Components.Schemas.Keys.OrderBy(name => name));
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
    }
}
