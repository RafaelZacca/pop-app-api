using Core.Supports.Configs;
using Core.Tests.Supports;
using System.Collections.Generic;
using System.Text;
using Xunit;

namespace Core.Tests.Supports.Configs
{
    public class JwtSigningKeyTests
    {
        // The key in .env.example.
        private const string ExampleKey = "local-dev-only-jwt-key-change-me-0123456789";
        private const string Rule = "must be a non-blank key of at least 32 bytes in UTF-8 (see .env.example).";

        // "\u00e9" (e acute) is 2 bytes in UTF-8, so these keys have one byte more than characters.
        public static TheoryData<string> TooShortKeys => new TheoryData<string>
        {
            new string('a', 15),
            new string('a', 31),
            "\u00e9" + new string('a', 29),
        };

        public static TheoryData<string> MinimumLengthKeys => new TheoryData<string>
        {
            new string('a', 32),
            "\u00e9" + new string('a', 30),
            ExampleKey,
            // Not trimmed: the trailing spaces count, because they are part of the signed bytes.
            new string('a', 30) + "  ",
        };

        private static StubConfiguration Configuration(string key)
        {
            var values = new Dictionary<string, string>();
            if (key != null)
            {
                values[JwtSigningKey.ConfigurationKey] = key;
            }
            return new StubConfiguration(values);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("                                        ")]
        public void Validate_BlankKey_ReportsKeyAndRule(string key)
        {
            var error = JwtSigningKey.Validate(Configuration(key));

            Assert.Equal("Configuration value 'Security:JwtKey' (Security__JwtKey) " + Rule, error);
        }

        [Theory]
        [MemberData(nameof(TooShortKeys))]
        public void Validate_TooShortKey_ReportsMinimum(string key)
        {
            Assert.True(Encoding.UTF8.GetByteCount(key) < 32);

            var error = JwtSigningKey.Validate(Configuration(key));

            Assert.NotNull(error);
            Assert.Contains("'Security:JwtKey'", error);
            Assert.Contains("(Security__JwtKey)", error);
            Assert.Contains("at least 32 bytes", error);
        }

        [Theory]
        [MemberData(nameof(MinimumLengthKeys))]
        public void Validate_MinimumLengthKey_IsAccepted(string key)
        {
            Assert.True(Encoding.UTF8.GetByteCount(key) >= 32);

            Assert.Null(JwtSigningKey.Validate(Configuration(key)));
        }

        [Fact]
        public void Validate_ExactlyMinimumBytesWithNonAscii_IsAccepted()
        {
            var key = "\u00e9" + new string('a', 30);
            Assert.Equal(31, key.Length);
            Assert.Equal(32, Encoding.UTF8.GetByteCount(key));

            Assert.Null(JwtSigningKey.Validate(Configuration(key)));
        }

        [Fact]
        public void Validate_NonAsciiKey_IsAccepted()
        {
            var key = "clave-\u00e9-\u00f1and\u00fa-0123456789abcdefghijklmnop";
            Assert.Equal(40, key.Length);

            Assert.Null(JwtSigningKey.Validate(Configuration(key)));
        }

        [Theory]
        [InlineData("canary-short")]
        [InlineData("canary-\u00e9-short")]
        public void Validate_InvalidKey_IsNotEchoed(string key)
        {
            var error = JwtSigningKey.Validate(Configuration(key));

            Assert.NotNull(error);
            Assert.DoesNotContain("canary", error);
            Assert.DoesNotContain("short", error);
        }

        [Fact]
        public void GetBytes_NonAsciiKey_ReturnsUtf8Bytes()
        {
            Assert.Equal(new byte[] { 0xC3, 0xA9 }, JwtSigningKey.GetBytes("\u00e9"));
        }

        [Fact]
        public void GetBytes_AsciiKey_MatchesAsciiEncoding()
        {
            // Tokens signed before the switch to UTF-8 used ASCII bytes; for ASCII keys they must stay valid.
            Assert.Equal(Encoding.ASCII.GetBytes(ExampleKey), JwtSigningKey.GetBytes(ExampleKey));
        }
    }
}
