using System.Text.RegularExpressions;

namespace Core.Supports.Idempotency
{
    /// <summary>The Idempotency-Key request header of <c>POST /recognitions</c>: its name, format and messages.</summary>
    public static class IdempotencyKey
    {
        public const string HeaderName = "Idempotency-Key";
        public const string ReplayedHeaderName = "Idempotency-Replayed";
        public const int MaxLength = 64;

        // The documented format. Validation uses \A and \z instead, so a trailing line break cannot match before "$".
        public const string Pattern = "^[A-Za-z0-9._-]{1,64}$";

        public const string InvalidMessage = "The Idempotency-Key header must be a single value of 1 to 64 characters: letters, digits, '.', '_' or '-'.";

        private static readonly Regex ValidKey = new Regex(@"\A[A-Za-z0-9._-]{1,64}\z", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        /// <summary>True when <paramref name="key"/> has 1 to 64 ASCII letters, digits, '.', '_' or '-'. Nothing is trimmed.</summary>
        public static bool IsValid(string key) => key != null && key.Length <= MaxLength && ValidKey.IsMatch(key);
    }
}
