using Core.Supports.Configs;
using Core.Tests.Supports;
using System.Collections.Generic;
using Xunit;

namespace Core.Tests.Supports.Configs
{
    public class StartupConfigurationTests
    {
        private const string ValidJwtKey = "local-dev-only-jwt-key-change-me-0123456789";
        private const string ValidConnectionString = "Server=nowhere,1433;Database=X;User Id=sa;Password=p;";
        private const string ValidAudDUrl = "https://api.audd.io/";
        private const string ValidLastFMUrl = "http://ws.audioscrobbler.com/2.0/";

        // Only the required settings: the AudD and Last.fm keys are left out on purpose.
        private static Dictionary<string, string> ValidValues() => new Dictionary<string, string>
        {
            [JwtSigningKey.ConfigurationKey] = ValidJwtKey,
            [StartupConfiguration.ConnectionStringKey] = ValidConnectionString,
            [UpstreamUrls.AudDUrlKey] = ValidAudDUrl,
            [UpstreamUrls.LastFMUrlKey] = ValidLastFMUrl,
        };

        private static StubConfiguration With(string key, string value)
        {
            var values = ValidValues();
            if (value == null)
            {
                values.Remove(key);
            }
            else
            {
                values[key] = value;
            }
            return new StubConfiguration(values);
        }

        [Fact]
        public void Validate_AllRequiredValid_ReturnsNoErrors()
        {
            Assert.Empty(StartupConfiguration.Validate(new StubConfiguration(ValidValues())));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("  ")]
        public void Validate_BlankConnectionString_ReportsIt(string connectionString)
        {
            var errors = StartupConfiguration.Validate(With(StartupConfiguration.ConnectionStringKey, connectionString));

            Assert.Equal(
                "Configuration value 'ConnectionStrings:DefaultConnection' (ConnectionStrings__DefaultConnection) must be set (see appsettings.Example.json).",
                Assert.Single(errors));
        }

        [Fact]
        public void Validate_InvalidJwtKey_ReportsOnlyTheKey()
        {
            var configuration = With(JwtSigningKey.ConfigurationKey, "canary-short");

            var error = Assert.Single(StartupConfiguration.Validate(configuration));

            Assert.Equal(JwtSigningKey.Validate(configuration), error);
            Assert.DoesNotContain("canary", error);
        }

        [Fact]
        public void Validate_SeveralInvalid_ReportsAllInOrder()
        {
            var values = ValidValues();
            values.Remove(JwtSigningKey.ConfigurationKey);
            values.Remove(StartupConfiguration.ConnectionStringKey);
            values[UpstreamUrls.AudDUrlKey] = "not-a-url";

            var errors = StartupConfiguration.Validate(new StubConfiguration(values));

            Assert.Collection(errors,
                error => Assert.Contains("'Security:JwtKey'", error),
                error => Assert.Contains("'ConnectionStrings:DefaultConnection'", error),
                error => Assert.Contains("'Api:AudDUrl'", error));
        }

        [Fact]
        public void Validate_OnlyUrlsInvalid_ReturnsUpstreamUrlMessages()
        {
            var values = ValidValues();
            values[UpstreamUrls.AudDUrlKey] = "not-a-url";
            values[UpstreamUrls.LastFMUrlKey] = "/relative";
            var configuration = new StubConfiguration(values);

            Assert.Equal(UpstreamUrls.Validate(configuration), StartupConfiguration.Validate(configuration));
        }

        [Fact]
        public void Validate_InvalidIdempotencySettings_AreReported()
        {
            var values = ValidValues();
            values[IdempotencySettings.TtlSecondsKey] = "0";
            values[IdempotencySettings.MaxEntriesKey] = "many";
            var configuration = new StubConfiguration(values);

            Assert.Equal(IdempotencySettings.Validate(configuration), StartupConfiguration.Validate(configuration));
            Assert.Equal(2, StartupConfiguration.Validate(configuration).Count);
        }
    }
}
