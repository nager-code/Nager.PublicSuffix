using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Nager.PublicSuffix.UnitTest.Helpers
{
    /// <summary>
    /// Answers every http request with a prepared response, so the http rule providers can be tested without network access
    /// </summary>
    internal sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responseFactory;

        /// <summary>
        /// The urls of all received requests
        /// </summary>
        public List<string> RequestUrls { get; } = new List<string>();

        public StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responseFactory)
        {
            this._responseFactory = responseFactory;
        }

        public static StubHttpMessageHandler WithContent(string content)
        {
            return new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(content) });
        }

        public static StubHttpMessageHandler WithStatusCode(HttpStatusCode statusCode)
        {
            return new StubHttpMessageHandler(_ => new HttpResponseMessage(statusCode) { Content = new StringContent(string.Empty) });
        }

        public static StubHttpMessageHandler WithException(Exception exception)
        {
            return new StubHttpMessageHandler(_ => throw exception);
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            this.RequestUrls.Add(request.RequestUri?.ToString());

            return Task.FromResult(this._responseFactory(request));
        }
    }
}
