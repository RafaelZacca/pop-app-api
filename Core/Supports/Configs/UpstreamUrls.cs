using Microsoft.Extensions.Configuration;
using System;
using System.Collections.Generic;

namespace Core.Supports.Configs
{
    /// <summary>Reads and checks the base URLs of the AudD and Last.fm APIs.</summary>
    public static class UpstreamUrls
    {
        public const string AudDUrlKey = "Api:AudDUrl";
        public const string LastFMUrlKey = "Api:LastFMUrl";

        private static readonly string[] Keys = { AudDUrlKey, LastFMUrlKey };

        /// <summary>Returns one message per key that is not an absolute http or https URL, in key order; empty when all are valid.</summary>
        public static IReadOnlyList<string> Validate(IConfiguration configuration)
        {
            var errors = new List<string>();

            foreach (var key in Keys)
            {
                if (!TryGetHttpUrl(configuration, key, out _))
                {
                    errors.Add(GetErrorMessage(key));
                }
            }

            return errors;
        }

        /// <summary>Returns the URL stored under <paramref name="key"/>, or throws if it is not an absolute http or https URL.</summary>
        public static Uri GetRequired(IConfiguration configuration, string key)
        {
            if (!TryGetHttpUrl(configuration, key, out var url))
            {
                throw new InvalidOperationException(GetErrorMessage(key));
            }

            return url;
        }

        private static bool TryGetHttpUrl(IConfiguration configuration, string key, out Uri url)
        {
            var value = configuration[key];

            return Uri.TryCreate(value, UriKind.Absolute, out url) && (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps);
        }

        // The value itself is not included because a URL can carry credentials.
        private static string GetErrorMessage(string key) =>
            $"Configuration value '{key}' ({ConfigurationKeys.ToEnvironmentVariableName(key)}) must be an absolute http or https URL (see appsettings.Example.json).";
    }
}
