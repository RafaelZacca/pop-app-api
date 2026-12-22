using System;
using System.Net;

namespace Core.Supports.Exceptions
{
    public class RecognitionFailedException : Exception
    {
        public const string InvalidRecordingMessage = "A base64-encoded audio recording is required.";
        public const string NoMatchMessage = "No song could be recognized in this recording.";
        public const string UnprocessableAudioMessage = "The recording could not be processed. Please try again with a clearer or longer recording.";
        public const string ServiceUnavailableMessage = "The music recognition service is unavailable right now. Please try again later.";
        public const string ServiceTimeoutMessage = "The music recognition service did not respond in time. Please try again later.";

        public HttpStatusCode StatusCode { get; }

        // Internal detail for the logs only; never returned to the client.
        public string Cause { get; }

        public RecognitionFailedException(HttpStatusCode statusCode, string message, string cause) : base(message)
        {
            StatusCode = statusCode;
            Cause = cause;
        }
    }
}
