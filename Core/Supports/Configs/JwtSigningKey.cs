using Microsoft.Extensions.Configuration;
using System.Text;

namespace Core.Supports.Configs
{
    /// <summary>
    /// The HS256 key that signs and validates login tokens. It lives in Core so the unit tests can reach it.
    /// </summary>
    public static class JwtSigningKey
    {
        public const string ConfigurationKey = "Security:JwtKey";

        // HS256 needs a key of at least 256 bits (RFC 7518 section 3.2).
        public const int MinimumBytes = 32;

        /// <summary>
        /// Returns the UTF-8 bytes of <paramref name="key"/>. Token signing and token validation must both use this,
        /// so a key with non-ASCII characters produces the same bytes on both sides.
        /// </summary>
        public static byte[] GetBytes(string key) => Encoding.UTF8.GetBytes(key);

        /// <summary>
        /// Returns null when the configured key is not blank and has at least <see cref="MinimumBytes"/> bytes;
        /// otherwise one error message. The key is not trimmed: the bytes counted are the bytes signed.
        /// </summary>
        public static string Validate(IConfiguration configuration)
        {
            var value = configuration[ConfigurationKey];
            if (!string.IsNullOrWhiteSpace(value) && GetBytes(value).Length >= MinimumBytes)
            {
                return null;
            }

            // The value itself is never included: it is a secret.
            return $"Configuration value '{ConfigurationKey}' ({ConfigurationKeys.ToEnvironmentVariableName(ConfigurationKey)}) " +
                $"must be a non-blank key of at least {MinimumBytes} bytes in UTF-8 (see .env.example).";
        }
    }
}
