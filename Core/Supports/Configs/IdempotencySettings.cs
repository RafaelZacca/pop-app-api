using Microsoft.Extensions.Configuration;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Core.Supports.Configs
{
    /// <summary>
    /// Reads and checks the optional limits of the Idempotency-Key store: how long a successful result is replayed,
    /// and how many keys are kept in memory. An unset or blank value uses the default.
    /// </summary>
    public static class IdempotencySettings
    {
        public const string TtlSecondsKey = "Idempotency:TtlSeconds";
        public const string MaxEntriesKey = "Idempotency:MaxEntries";

        public const int DefaultTtlSeconds = 120;
        public const int DefaultMaxEntries = 1000;

        private static readonly string[] Keys = { TtlSecondsKey, MaxEntriesKey };

        /// <summary>Returns one message per key that is set but is not a positive whole number, in key order; empty when all are valid.</summary>
        public static IReadOnlyList<string> Validate(IConfiguration configuration)
        {
            var errors = new List<string>();

            foreach (var key in Keys)
            {
                if (!TryGetPositive(configuration, key, 0, out _))
                {
                    errors.Add(GetErrorMessage(key));
                }
            }

            return errors;
        }

        /// <summary>Returns the configured time a successful result is replayed, or throws if the value is set but invalid.</summary>
        public static TimeSpan GetTtl(IConfiguration configuration) =>
            TimeSpan.FromSeconds(GetPositive(configuration, TtlSecondsKey, DefaultTtlSeconds));

        /// <summary>Returns the configured maximum number of stored keys, or throws if the value is set but invalid.</summary>
        public static int GetMaxEntries(IConfiguration configuration) =>
            GetPositive(configuration, MaxEntriesKey, DefaultMaxEntries);

        private static int GetPositive(IConfiguration configuration, string key, int defaultValue)
        {
            if (!TryGetPositive(configuration, key, defaultValue, out var value))
            {
                throw new InvalidOperationException(GetErrorMessage(key));
            }

            return value;
        }

        private static bool TryGetPositive(IConfiguration configuration, string key, int defaultValue, out int value)
        {
            var text = configuration[key];
            if (string.IsNullOrWhiteSpace(text))
            {
                value = defaultValue;
                return true;
            }

            return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value > 0;
        }

        // The value itself is not included, like the other startup checks.
        private static string GetErrorMessage(string key) =>
            $"Configuration value '{key}' ({ConfigurationKeys.ToEnvironmentVariableName(key)}) must be a positive whole number when set (see appsettings.Example.json).";
    }
}
