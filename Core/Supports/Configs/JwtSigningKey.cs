using System.Text;

namespace Core.Supports.Configs
{
    /// <summary>
    /// The HS256 key that signs and validates login tokens. It lives in Core so the unit tests can reach it.
    /// </summary>
    public static class JwtSigningKey
    {
        public const string ConfigurationKey = "Security:JwtKey";

        /// <summary>
        /// Returns the UTF-8 bytes of <paramref name="key"/>. Token signing and token validation must both use this,
        /// so a key with non-ASCII characters produces the same bytes on both sides.
        /// </summary>
        public static byte[] GetBytes(string key) => Encoding.UTF8.GetBytes(key);
    }
}
