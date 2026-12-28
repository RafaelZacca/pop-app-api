using Core.Supports.Configs;
using Core.Tests.Supports;
using System;
using System.Collections.Generic;
using Xunit;

namespace Core.Tests.Supports.Configs
{
    public class IdempotencySettingsTests
    {
        private const string TtlMessage = "Configuration value 'Idempotency:TtlSeconds' (Idempotency__TtlSeconds) must be a positive whole number when set (see appsettings.Example.json).";
        private const string MaxEntriesMessage = "Configuration value 'Idempotency:MaxEntries' (Idempotency__MaxEntries) must be a positive whole number when set (see appsettings.Example.json).";

        private static StubConfiguration Configuration(string ttlSeconds, string maxEntries)
        {
            var values = new Dictionary<string, string>();
            if (ttlSeconds != null)
            {
                values[IdempotencySettings.TtlSecondsKey] = ttlSeconds;
            }
            if (maxEntries != null)
            {
                values[IdempotencySettings.MaxEntriesKey] = maxEntries;
            }
            return new StubConfiguration(values);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("  ")]
        public void UnsetOrBlank_UsesTheDefaults(string value)
        {
            var configuration = Configuration(value, value);

            Assert.Empty(IdempotencySettings.Validate(configuration));
            Assert.Equal(TimeSpan.FromSeconds(120), IdempotencySettings.GetTtl(configuration));
            Assert.Equal(1000, IdempotencySettings.GetMaxEntries(configuration));
        }

        [Fact]
        public void PositiveWholeNumbers_AreRead()
        {
            var configuration = Configuration("30", "5");

            Assert.Empty(IdempotencySettings.Validate(configuration));
            Assert.Equal(TimeSpan.FromSeconds(30), IdempotencySettings.GetTtl(configuration));
            Assert.Equal(5, IdempotencySettings.GetMaxEntries(configuration));
        }

        [Theory]
        [InlineData("0")]
        [InlineData("-1")]
        [InlineData("abc")]
        [InlineData("1.5")]
        [InlineData(" 30")]
        public void InvalidTtl_IsReportedAndThrows(string value)
        {
            var configuration = Configuration(value, null);

            Assert.Equal(TtlMessage, Assert.Single(IdempotencySettings.Validate(configuration)));
            Assert.Equal(TtlMessage, Assert.Throws<InvalidOperationException>(() => IdempotencySettings.GetTtl(configuration)).Message);
            Assert.Equal(1000, IdempotencySettings.GetMaxEntries(configuration));
        }

        [Theory]
        [InlineData("0")]
        [InlineData("-1")]
        [InlineData("abc")]
        [InlineData("1.5")]
        public void InvalidMaxEntries_IsReportedAndThrows(string value)
        {
            var configuration = Configuration(null, value);

            Assert.Equal(MaxEntriesMessage, Assert.Single(IdempotencySettings.Validate(configuration)));
            Assert.Equal(MaxEntriesMessage, Assert.Throws<InvalidOperationException>(() => IdempotencySettings.GetMaxEntries(configuration)).Message);
            Assert.Equal(TimeSpan.FromSeconds(120), IdempotencySettings.GetTtl(configuration));
        }

        [Fact]
        public void BothInvalid_AreReportedInKeyOrderWithoutTheValues()
        {
            var errors = IdempotencySettings.Validate(Configuration("canary-ttl", "canary-max"));

            Assert.Equal(new[] { TtlMessage, MaxEntriesMessage }, errors);
            Assert.All(errors, error => Assert.DoesNotContain("canary", error));
        }
    }
}
