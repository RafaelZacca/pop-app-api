using Microsoft.Extensions.Configuration;
using System.Collections.Generic;

namespace Core.Supports.Configs
{
    /// <summary>
    /// Every setting that must be valid before the app starts; Program.Main logs these as one entry and exits 1.
    /// </summary>
    public static class StartupConfiguration
    {
        public const string ConnectionStringKey = "ConnectionStrings:DefaultConnection";

        /// <summary>
        /// Returns one message per invalid setting, in this order: the JWT key, the connection string, the
        /// upstream URLs, then the idempotency limits. Empty when all are valid. No message includes the configured value.
        /// </summary>
        public static IReadOnlyList<string> Validate(IConfiguration configuration)
        {
            var errors = new List<string>();

            var jwtKeyError = JwtSigningKey.Validate(configuration);
            if (jwtKeyError != null)
            {
                errors.Add(jwtKeyError);
            }

            // Same value as GetConnectionString("DefaultConnection"). Only presence is checked here;
            // whether the server is reachable is a runtime concern.
            if (string.IsNullOrWhiteSpace(configuration[ConnectionStringKey]))
            {
                errors.Add($"Configuration value '{ConnectionStringKey}' ({ConfigurationKeys.ToEnvironmentVariableName(ConnectionStringKey)}) " +
                    "must be set (see appsettings.Example.json).");
            }

            errors.AddRange(UpstreamUrls.Validate(configuration));
            errors.AddRange(IdempotencySettings.Validate(configuration));

            return errors;
        }
    }
}
