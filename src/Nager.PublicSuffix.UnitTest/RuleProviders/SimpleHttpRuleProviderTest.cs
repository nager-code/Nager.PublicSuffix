using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Nager.PublicSuffix.Exceptions;
using Nager.PublicSuffix.Models;
using Nager.PublicSuffix.RuleProviders;
using Nager.PublicSuffix.UnitTest.Helpers;
using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Nager.PublicSuffix.UnitTest.RuleProviders
{
    [TestClass]
    public class SimpleHttpRuleProviderTest
    {
        private const string DefaultDataUrl = "https://publicsuffix.org/list/public_suffix_list.dat";

        private const string RuleData = """
            // ===BEGIN ICANN DOMAINS===
            com
            uk
            co.uk
            // ===END ICANN DOMAINS===
            // ===BEGIN PRIVATE DOMAINS===
            blogspot.com
            // ===END PRIVATE DOMAINS===
            """;

        /// <summary>
        /// The HttpClient of the caller is not disposed with the rule provider, a second call of Dispose has no effect
        /// </summary>
        [TestMethod]
        public async Task Dispose_WithHttpClientOfCaller_KeepsHttpClientUsable()
        {
            using var httpClient = new HttpClient(StubHttpMessageHandler.WithContent(RuleData));

            var ruleProvider = new SimpleHttpRuleProvider(httpClient: httpClient);
            await ruleProvider.BuildAsync();

            ruleProvider.Dispose();
            ruleProvider.Dispose();

            using var response = await httpClient.GetAsync(DefaultDataUrl);
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        }

        [TestMethod]
        public async Task BuildAsync_DownloadsRulesFromDefaultDataUrl()
        {
            var httpMessageHandler = StubHttpMessageHandler.WithContent(RuleData);
            using var httpClient = new HttpClient(httpMessageHandler);

            using var ruleProvider = new SimpleHttpRuleProvider(httpClient: httpClient);
            await ruleProvider.BuildAsync();

            CollectionAssert.AreEqual(new[] { DefaultDataUrl }, httpMessageHandler.RequestUrls);

            var domainParser = new DomainParser(ruleProvider);
            Assert.AreEqual("test.co.uk", domainParser.Parse("www.test.co.uk")?.RegistrableDomain);
            Assert.AreEqual("test.blogspot.com", domainParser.Parse("www.test.blogspot.com")?.RegistrableDomain);
        }

        [TestMethod]
        public async Task BuildAsync_DataUrlFromConfiguration_IsUsed()
        {
            var httpMessageHandler = StubHttpMessageHandler.WithContent(RuleData);
            using var httpClient = new HttpClient(httpMessageHandler);
            var configuration = ConfigurationHelper.Create("DataUrl", "https://example.com/custom_list.dat");

            using var ruleProvider = new SimpleHttpRuleProvider(configuration, httpClient);
            await ruleProvider.BuildAsync();

            CollectionAssert.AreEqual(new[] { "https://example.com/custom_list.dat" }, httpMessageHandler.RequestUrls);
        }

        [TestMethod]
        public async Task BuildAsync_DivisionFilter_LoadsOnlyRulesOfDivision()
        {
            using var httpClient = new HttpClient(StubHttpMessageHandler.WithContent(RuleData));

            using var ruleProvider = new SimpleHttpRuleProvider(httpClient: httpClient, tldRuleDivisionFilter: TldRuleDivisionFilter.ICANNOnly);
            await ruleProvider.BuildAsync();

            var domainParser = new DomainParser(ruleProvider);
            Assert.AreEqual("blogspot.com", domainParser.Parse("www.test.blogspot.com")?.RegistrableDomain);
        }

        [TestMethod]
        [DataRow(HttpStatusCode.NotFound)]
        [DataRow(HttpStatusCode.InternalServerError)]
        public async Task BuildAsync_DownloadFailsWithStatusCode_ThrowsRuleLoadException(HttpStatusCode statusCode)
        {
            using var httpClient = new HttpClient(StubHttpMessageHandler.WithStatusCode(statusCode));

            using var ruleProvider = new SimpleHttpRuleProvider(httpClient: httpClient);
            var exception = await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync());

            //The cause must be visible without a logger
            Assert.Contains($"StatusCode:{(int)statusCode}", exception.Message);
            Assert.IsNull(ruleProvider.GetDomainDataStructure());
        }

        [TestMethod]
        public async Task BuildAsync_DownloadFailsWithException_ThrowsRuleLoadException()
        {
            using var httpClient = new HttpClient(StubHttpMessageHandler.WithException(new HttpRequestException("No network")));

            using var ruleProvider = new SimpleHttpRuleProvider(httpClient: httpClient);
            var exception = await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync());

            Assert.IsInstanceOfType<HttpRequestException>(exception.InnerException);
            Assert.Contains("No network", exception.Message);
            Assert.IsNull(ruleProvider.GetDomainDataStructure());
        }

        /// <summary>
        /// The log entry of a failed download contains the exception of the download, not the <see cref="RuleLoadException"/> that reports it
        /// </summary>
        [TestMethod]
        public async Task BuildAsync_DownloadFailsWithException_LogsExceptionOfDownload()
        {
            var downloadException = new HttpRequestException("No network");
            using var httpClient = new HttpClient(StubHttpMessageHandler.WithException(downloadException));
            var logger = LoggerHelper.GetLogger<SimpleHttpRuleProvider>();

            using var ruleProvider = new SimpleHttpRuleProvider(httpClient: httpClient, logger: logger.Object);
            var exception = await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync());

            Assert.AreSame(downloadException, exception.InnerException);
            logger.Verify(x => x.Log(
                Microsoft.Extensions.Logging.LogLevel.Error,
                It.Is<Microsoft.Extensions.Logging.EventId>(id => id.Id == 5),
                It.IsAny<It.IsAnyType>(),
                downloadException,
                It.IsAny<Func<It.IsAnyType, Exception, string>>()), Times.Once());
        }

        [TestMethod]
        [DataRow("")]
        [DataRow("// a response without a rule")]
        [DataRow("<!DOCTYPE html>\n<html><body>Service Unavailable</body></html>")]
        [DataRow("{\"error\":\"not found\"}")]
        public async Task BuildAsync_UnusableResponse_ThrowsRuleLoadException(string content)
        {
            using var httpClient = new HttpClient(StubHttpMessageHandler.WithContent(content));

            using var ruleProvider = new SimpleHttpRuleProvider(httpClient: httpClient);
            await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync());

            Assert.IsNull(ruleProvider.GetDomainDataStructure());
        }

        [TestMethod]
        [DataRow("")]
        [DataRow("// a response without a rule\n")]
        [DataRow("<!DOCTYPE html>\n<html><body>Service Unavailable</body></html>")]
        [DataRow("com\nfoo..bar\n")]
        public async Task BuildAsync_UnusableResponse_KeepsExistingRules(string content)
        {
            var responseContent = RuleData;
            using var httpClient = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(responseContent) }));

            using var ruleProvider = new SimpleHttpRuleProvider(httpClient: httpClient);
            await ruleProvider.BuildAsync();
            var domainDataStructure = ruleProvider.GetDomainDataStructure();

            responseContent = content;

            await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync());
            Assert.AreSame(domainDataStructure, ruleProvider.GetDomainDataStructure());
        }

        [TestMethod]
        public async Task BuildAsync_InvalidRule_ThrowsRuleLoadException()
        {
            using var httpClient = new HttpClient(StubHttpMessageHandler.WithContent("com\nfoo..bar\n"));

            using var ruleProvider = new SimpleHttpRuleProvider(httpClient: httpClient);

            var exception = await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync());

            Assert.IsInstanceOfType<FormatException>(exception.InnerException);
            Assert.IsNull(ruleProvider.GetDomainDataStructure());
        }

        /// <summary>
        /// A response that starts with two rules and continues with comment lines of 1024 bytes, the content has no announced length
        /// </summary>
        internal static GeneratedStream CreateLargeResponseStream(long length)
        {
            var prefix = "com\nuk\n//" + new string('x', 1024 - 10) + "\n";
            var commentLine = "//" + new string('x', 1024 - 3) + "\n";

            return new GeneratedStream(Encoding.ASCII.GetBytes(prefix), Encoding.ASCII.GetBytes(commentLine), length);
        }

        //The size of the download is limited to 16 MiB, one more byte is too much
        [TestMethod]
        [DataRow(0, false)]
        [DataRow(1, true)]
        public async Task BuildAsync_ResponseWithMaximumSize_IsLimited(int additionalBytes, bool expectFailure)
        {
            var stream = CreateLargeResponseStream(16 * 1024 * 1024 + additionalBytes);
            using var httpClient = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(stream) }));

            using var ruleProvider = new SimpleHttpRuleProvider(httpClient: httpClient);

            if (!expectFailure)
            {
                await ruleProvider.BuildAsync();

                Assert.AreEqual("example.com", new DomainParser(ruleProvider).Parse("www.example.com")?.RegistrableDomain);
                return;
            }

            var exception = await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync());

            Assert.IsInstanceOfType<InvalidDataException>(exception.InnerException);
            Assert.Contains("maximum download size", exception.Message);
            Assert.IsNull(ruleProvider.GetDomainDataStructure());
        }

        /// <summary>
        /// A large response is not read up to its end, the download fails as soon as the limit is reached
        /// </summary>
        [TestMethod]
        public async Task BuildAsync_ResponseLargerThanMaximum_KeepsExistingRules()
        {
            GeneratedStream largeResponseStream = null;
            using var httpClient = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = largeResponseStream is null ? new StringContent(RuleData) : new StreamContent(largeResponseStream)
            }));

            using var ruleProvider = new SimpleHttpRuleProvider(httpClient: httpClient);
            await ruleProvider.BuildAsync();
            var domainDataStructure = ruleProvider.GetDomainDataStructure();

            largeResponseStream = CreateLargeResponseStream(64L * 1024 * 1024);

            var exception = await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync());

            Assert.IsInstanceOfType<InvalidDataException>(exception.InnerException);
            Assert.AreSame(domainDataStructure, ruleProvider.GetDomainDataStructure());
            Assert.IsLessThan(17L * 1024 * 1024, largeResponseStream.BytesRead);
        }

        //A response with an announced length above the limit is not read at all
        [TestMethod]
        public async Task BuildAsync_AnnouncedLengthLargerThanMaximum_ThrowsRuleLoadException()
        {
            var stream = CreateLargeResponseStream(1024);
            using var httpClient = new HttpClient(new StubHttpMessageHandler(_ =>
            {
                var content = new StreamContent(stream);
                content.Headers.ContentLength = 16 * 1024 * 1024 + 1;

                return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
            }));

            using var ruleProvider = new SimpleHttpRuleProvider(httpClient: httpClient);

            var exception = await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync());

            Assert.IsInstanceOfType<InvalidDataException>(exception.InnerException);
            Assert.AreEqual(0, stream.BytesRead);
            Assert.IsNull(ruleProvider.GetDomainDataStructure());
        }

        [TestMethod]
        public async Task BuildAsync_Canceled_ThrowsOperationCanceledException()
        {
            using var httpClient = new HttpClient(StubHttpMessageHandler.WithContent(RuleData));
            using var cancellationTokenSource = new CancellationTokenSource();
            cancellationTokenSource.Cancel();

            using var ruleProvider = new SimpleHttpRuleProvider(httpClient: httpClient);

            //A cancellation by the caller is not reported as a failure of the download
            await Assert.ThrowsAsync<OperationCanceledException>(() => ruleProvider.BuildAsync(cancellationToken: cancellationTokenSource.Token));
            Assert.IsNull(ruleProvider.GetDomainDataStructure());
        }

        /// <summary>
        /// A server that sends the headers and the first rules but then nothing more
        /// </summary>
        private static StubHttpMessageHandler CreateStalledHttpMessageHandler(out StalledStream stalledStream)
        {
            var stream = new StalledStream(Encoding.UTF8.GetBytes("// ===BEGIN ICANN DOMAINS===\ncom\nuk\n"));
            stalledStream = stream;

            return new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(stream) });
        }

        /// <summary>
        /// The timeout of the HttpClient ends with the headers of the response, the rule provider applies it to the complete download
        /// </summary>
        [TestMethod]
        [Timeout(60000)]
        public async Task BuildAsync_DownloadStalls_ThrowsRuleLoadExceptionAfterTimeout()
        {
            using var httpClient = new HttpClient(CreateStalledHttpMessageHandler(out var stalledStream)) { Timeout = TimeSpan.FromMilliseconds(250) };

            using var ruleProvider = new SimpleHttpRuleProvider(httpClient: httpClient);

            var stopwatch = Stopwatch.StartNew();
            var exception = await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync());
            stopwatch.Stop();

            //The cause must be visible without a logger
            Assert.IsInstanceOfType<TimeoutException>(exception.InnerException);
            Assert.Contains("timeout of the HttpClient (00:00:00.2500000)", exception.Message);
            Assert.Contains(DefaultDataUrl, exception.Message);

            Assert.IsGreaterThanOrEqualTo(200, stopwatch.ElapsedMilliseconds);
            Assert.IsLessThan(30000, stopwatch.ElapsedMilliseconds);

            //The connection is closed and the incomplete list is not used
            Assert.IsTrue(stalledStream.IsDisposed);
            Assert.IsNull(ruleProvider.GetDomainDataStructure());
        }

        [TestMethod]
        [Timeout(60000)]
        public async Task BuildAsync_DownloadStalls_KeepsExistingRules()
        {
            HttpContent responseContent = new StringContent(RuleData);
            using var httpClient = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = responseContent }))
            {
                Timeout = TimeSpan.FromMilliseconds(250)
            };

            using var ruleProvider = new SimpleHttpRuleProvider(httpClient: httpClient);
            await ruleProvider.BuildAsync();
            var domainDataStructure = ruleProvider.GetDomainDataStructure();

            responseContent = new StreamContent(new StalledStream(Encoding.UTF8.GetBytes("com\nuk\n")));

            await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync());
            Assert.AreSame(domainDataStructure, ruleProvider.GetDomainDataStructure());
        }

        /// <summary>
        /// A pending read does not observe the cancellation token, the cancellation must end it anyway
        /// </summary>
        [TestMethod]
        [Timeout(60000)]
        public async Task BuildAsync_DownloadStallsAndCanceled_ThrowsOperationCanceledException()
        {
            using var httpClient = new HttpClient(CreateStalledHttpMessageHandler(out var stalledStream)) { Timeout = Timeout.InfiniteTimeSpan };
            using var cancellationTokenSource = new CancellationTokenSource(TimeSpan.FromMilliseconds(250));

            using var ruleProvider = new SimpleHttpRuleProvider(httpClient: httpClient);

            //A cancellation by the caller is not reported as a failure of the download
            await Assert.ThrowsAsync<OperationCanceledException>(() => ruleProvider.BuildAsync(cancellationToken: cancellationTokenSource.Token));

            Assert.IsTrue(stalledStream.IsDisposed);
            Assert.IsNull(ruleProvider.GetDomainDataStructure());
        }

        [TestMethod]
        public async Task BuildAsync_HttpClientWithoutTimeout_LoadsRules()
        {
            using var httpClient = new HttpClient(StubHttpMessageHandler.WithContent(RuleData)) { Timeout = Timeout.InfiniteTimeSpan };

            using var ruleProvider = new SimpleHttpRuleProvider(httpClient: httpClient);
            await ruleProvider.BuildAsync();

            Assert.AreEqual("test.co.uk", new DomainParser(ruleProvider).Parse("www.test.co.uk")?.RegistrableDomain);
        }
    }
}
