using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Core.Tests.Supports
{
    /// <summary>
    /// Test double for HttpClient: records every request and answers with a fixed response,
    /// throws a given exception, or never answers (so the client's own timeout fires).
    /// </summary>
    public class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _respond;

        public List<Uri> RequestUris { get; } = new List<Uri>();
        public List<string> RequestBodies { get; } = new List<string>();

        // The parts of each multipart request (an empty list for any other request), read before the content is disposed.
        public List<List<FormPart>> RequestParts { get; } = new List<List<FormPart>>();

        public class FormPart
        {
            public string Name { get; set; }
            public string FileName { get; set; }
            public string MediaType { get; set; }
            public byte[] Bytes { get; set; }
        }

        private StubHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond)
        {
            _respond = respond;
        }

        public static StubHttpMessageHandler Returning(HttpStatusCode statusCode, string body, string mediaType = "application/json")
        {
            return new StubHttpMessageHandler((_, __) => Task.FromResult(Response(statusCode, body, mediaType)));
        }

        public static StubHttpMessageHandler Throwing(Exception exception)
        {
            return new StubHttpMessageHandler((_, __) => Task.FromException<HttpResponseMessage>(exception));
        }

        public static StubHttpMessageHandler NeverResponding()
        {
            return new StubHttpMessageHandler(async (_, cancellationToken) =>
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
                throw new InvalidOperationException("Unreachable");
            });
        }

        // Waits for the gate, then answers every request with a fixed response.
        public static StubHttpMessageHandler Gated(Task gate, HttpStatusCode statusCode, string body, string mediaType = "application/json")
        {
            return new StubHttpMessageHandler(async (_, __) =>
            {
                await gate;
                return Response(statusCode, body, mediaType);
            });
        }

        // Answers each request with whatever the route function returns for it.
        public static StubHttpMessageHandler Routing(Func<HttpRequestMessage, HttpResponseMessage> route)
        {
            return new StubHttpMessageHandler((request, _) => Task.FromResult(route(request)));
        }

        public static HttpResponseMessage Response(HttpStatusCode statusCode, string body, string mediaType = "application/json")
        {
            return new HttpResponseMessage(statusCode)
            {
                Content = new StringContent(body, Encoding.UTF8, mediaType)
            };
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestUris.Add(request.RequestUri);
            RequestBodies.Add(request.Content == null ? null : await request.Content.ReadAsStringAsync());
            RequestParts.Add(await ReadParts(request.Content));
            return await _respond(request, cancellationToken);
        }

        private static async Task<List<FormPart>> ReadParts(HttpContent content)
        {
            var parts = new List<FormPart>();

            if (content is MultipartContent multipart)
            {
                foreach (var part in multipart)
                {
                    parts.Add(new FormPart
                    {
                        Name = part.Headers.ContentDisposition?.Name?.Trim('"'),
                        FileName = part.Headers.ContentDisposition?.FileName?.Trim('"'),
                        MediaType = part.Headers.ContentType?.MediaType,
                        Bytes = await part.ReadAsByteArrayAsync()
                    });
                }
            }

            return parts;
        }
    }
}
