using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;

namespace Core.Tests.Supports
{
    /// <summary>Hosting environment with fixed values; the file providers are empty.</summary>
    public class StubWebHostEnvironment : IWebHostEnvironment
    {
        public StubWebHostEnvironment(string applicationName)
        {
            ApplicationName = applicationName;
        }

        public string ApplicationName { get; set; }

        public string EnvironmentName { get; set; } = "Development";

        public string ContentRootPath { get; set; } = string.Empty;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();

        public string WebRootPath { get; set; } = string.Empty;

        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    }
}
