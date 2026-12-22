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
            return await _respond(request, cancellationToken);
        }
    }
}
