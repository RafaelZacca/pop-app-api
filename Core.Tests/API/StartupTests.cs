using API;
using Core.Supports.Configs;
using Core.Supports.Idempotency;
using Core.Tests.Supports;
using Database.Models;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using System;
using System.Collections.Generic;
using Xunit;

namespace Core.Tests.API
{
    /// <summary>
    /// <c>Startup.ConfigureServices</c> runs while the host is built, before <c>Program.Main</c> checks the settings,
    /// so it must not read a setting that can be invalid: that check would never get to report it.
    /// </summary>
    public class StartupTests
    {
        private static ServiceCollection ConfigureServices(string ttlSeconds, string maxEntries)
        {
            var values = new Dictionary<string, string>
            {
                [JwtSigningKey.ConfigurationKey] = "local-dev-only-jwt-key-change-me-0123456789",
                [StartupConfiguration.ConnectionStringKey] = "Server=nowhere,1433;Database=X;User Id=sa;Password=p;",
                [UpstreamUrls.AudDUrlKey] = "https://api.audd.io/",
                [UpstreamUrls.LastFMUrlKey] = "http://ws.audioscrobbler.com/2.0/",
                [IdempotencySettings.TtlSecondsKey] = ttlSeconds,
                [IdempotencySettings.MaxEntriesKey] = maxEntries
            };
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();

            var environment = new StubWebHostEnvironment(typeof(Startup).Assembly.GetName().Name);
            var services = new ServiceCollection();
            services.AddSingleton<IWebHostEnvironment>(environment);
            services.AddSingleton<IHostEnvironment>(environment);
            services.AddLogging();
            new Startup(configuration).ConfigureServices(services);
            return services;
        }

        [Theory]
        [InlineData("abc", "1000")]
        [InlineData("120", "0")]
        public void ConfigureServices_InvalidIdempotencySetting_DoesNotThrow(string ttlSeconds, string maxEntries)
        {
            var services = ConfigureServices(ttlSeconds, maxEntries);

            // The value is only read when the store is first used, which Program.Main prevents for an invalid one.
            using var provider = services.BuildServiceProvider();
            var ex = Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<IdempotencyStore<RecognizedSongModel>>());
            Assert.Contains("must be a positive whole number when set", ex.Message);
        }

        [Fact]
        public void ConfigureServices_ValidSettings_RegistersOneSharedStore()
        {
            using var provider = ConfigureServices("30", "5").BuildServiceProvider();

            var store = provider.GetRequiredService<IdempotencyStore<RecognizedSongModel>>();

            Assert.Same(store, provider.GetRequiredService<IdempotencyStore<RecognizedSongModel>>());
        }
    }
}
