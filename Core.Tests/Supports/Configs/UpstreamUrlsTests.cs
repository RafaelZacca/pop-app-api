using Core.Supports.Configs;
using Core.Tests.Supports;
using System;
using System.Collections.Generic;
using Xunit;

namespace Core.Tests.Supports.Configs
{
    public class UpstreamUrlsTests
    {
        private const string ValidAudDUrl = "https://api.audd.io/";
        private const string ValidLastFMUrl = "http://ws.audioscrobbler.com/2.0/";
        private const string Rule = "must be an absolute http or https URL (see appsettings.Example.json).";

        private static StubConfiguration Configuration(string audDUrl, string lastFMUrl)
        {
            var values = new Dictionary<string, string>();
            if (audDUrl != null)
            {
                values[UpstreamUrls.AudDUrlKey] = audDUrl;
            }
            if (lastFMUrl != null)
            {
                values[UpstreamUrls.LastFMUrlKey] = lastFMUrl;
            }
            return new StubConfiguration(values);
        }

        [Theory]
        [InlineData("http://api.audd.io/", "http://ws.audioscrobbler.com/2.0/")]
        [InlineData("https://api.audd.io/", "https://ws.audioscrobbler.com/2.0/")]
        public void Validate_BothValid_ReturnsNoErrors(string audDUrl, string lastFMUrl)
        {
            Assert.Empty(UpstreamUrls.Validate(Configuration(audDUrl, lastFMUrl)));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("not-a-url")]
        [InlineData("ftp://x/")]
        [InlineData("/relative")]
        public void Validate_InvalidAudDUrl_ReportsOnlyAudD(string audDUrl)
        {
            var errors = UpstreamUrls.Validate(Configuration(audDUrl, ValidLastFMUrl));

            var error = Assert.Single(errors);
            Assert.Contains("'Api:AudDUrl'", error);
            Assert.Contains("(Api__AudDUrl)", error);
            Assert.Contains(Rule, error);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("not-a-url")]
        [InlineData("ftp://x/")]
        [InlineData("/relative")]
        public void Validate_InvalidLastFMUrl_ReportsOnlyLastFM(string lastFMUrl)
        {
            var errors = UpstreamUrls.Validate(Configuration(ValidAudDUrl, lastFMUrl));

            var error = Assert.Single(errors);
            Assert.Contains("'Api:LastFMUrl'", error);
            Assert.Contains("(Api__LastFMUrl)", error);
            Assert.Contains(Rule, error);
        }

        [Fact]
        public void Validate_BothInvalid_ReportsBothInKeyOrder()
        {
            var errors = UpstreamUrls.Validate(Configuration("not-a-url", "/relative"));

            Assert.Collection(errors,
                error => Assert.Contains("'Api:AudDUrl'", error),
                error => Assert.Contains("'Api:LastFMUrl'", error));
        }

        [Fact]
        public void Validate_InvalidAudDUrl_ReturnsTheDocumentedMessage()
        {
            var errors = UpstreamUrls.Validate(Configuration("not-a-url", ValidLastFMUrl));

            Assert.Equal(
                "Configuration value 'Api:AudDUrl' (Api__AudDUrl) must be an absolute http or https URL (see appsettings.Example.json).",
                Assert.Single(errors));
        }

        [Fact]
        public void Validate_InvalidValue_IsNotEchoed()
        {
            var errors = UpstreamUrls.Validate(Configuration("ftp://user:secret@host/", ValidLastFMUrl));

            Assert.DoesNotContain("secret", Assert.Single(errors));
        }

        [Fact]
        public void GetRequired_ValidUrl_ReturnsIt()
        {
            var url = UpstreamUrls.GetRequired(Configuration(ValidAudDUrl, ValidLastFMUrl), UpstreamUrls.LastFMUrlKey);

            Assert.Equal(new Uri(ValidLastFMUrl), url);
        }

        [Fact]
        public void GetRequired_InvalidUrl_ThrowsWithTheSameMessage()
        {
            var configuration = Configuration("not-a-url", ValidLastFMUrl);

            var ex = Assert.Throws<InvalidOperationException>(() => UpstreamUrls.GetRequired(configuration, UpstreamUrls.AudDUrlKey));

            Assert.Equal(Assert.Single(UpstreamUrls.Validate(configuration)), ex.Message);
        }
    }
}
