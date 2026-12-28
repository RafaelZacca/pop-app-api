using System;

namespace Core.Supports.Exceptions
{
    /// <summary>Thrown when an Idempotency-Key is sent again by the same user with a different recording.</summary>
    public class IdempotencyKeyReusedException : Exception
    {
        public const string ReusedKeyMessage = "This Idempotency-Key was already used with a different recording. Send a new key for a new recording.";

        public IdempotencyKeyReusedException() : base(ReusedKeyMessage)
        {
        }
    }
}
