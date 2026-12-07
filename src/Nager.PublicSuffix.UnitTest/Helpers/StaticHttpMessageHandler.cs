using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Nager.PublicSuffix.UnitTest.Helpers
{
    /// <summary>
    /// A http message handler that always answers with the same content
    /// </summary>
    public class StaticHttpMessageHandler : HttpMessageHandler
    {
        public string Content { get; set; }
        public HttpStatusCode StatusCode { get; set; }
        public int RequestCount { get; private set; }

        public StaticHttpMessageHandler(
            string content,
            HttpStatusCode statusCode = HttpStatusCode.OK)
        {
            this.Content = content;
            this.StatusCode = statusCode;
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            this.RequestCount++;

            var response = new HttpResponseMessage(this.StatusCode)
            {
                Content = new StringContent(this.Content, Encoding.UTF8, "text/plain")
            };

            return Task.FromResult(response);
        }
    }
}
