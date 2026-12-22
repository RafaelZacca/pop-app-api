using Core.Supports.Configs;
using System.Text;
using Xunit;

namespace Core.Tests.Supports.Configs
{
    public class JwtSigningKeyTests
    {
        // The key in .env.example.
        private const string ExampleKey = "local-dev-only-jwt-key-change-me-0123456789";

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
