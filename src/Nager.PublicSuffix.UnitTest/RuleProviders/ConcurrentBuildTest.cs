using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Nager.PublicSuffix.Exceptions;
using Nager.PublicSuffix.RuleProviders;
using Nager.PublicSuffix.UnitTest.Helpers;
using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Nager.PublicSuffix.UnitTest.RuleProviders
{
    /// <summary>
    /// Calls of BuildAsync of the same rule provider at the same time, for example a background update and the start of the application
    /// </summary>
    [TestClass]
    public class ConcurrentBuildTest
    {
        private const string RuleData = "com\nuk\nco.uk\n";

        /// <summary>
        /// Holds every request until <see cref="Release"/> is called and counts the requests
        /// </summary>
        private sealed class GatedHttpMessageHandler : HttpMessageHandler
        {
            private readonly TaskCompletionSource<bool> _gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            private readonly TaskCompletionSource<bool> _firstRequestReceived = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            private readonly Func<int, HttpStatusCode> _statusCodeOfRequest;
            private int _requestCount;
            private int _runningRequestCount;
            private int _maximumRunningRequestCount;

            public GatedHttpMessageHandler(Func<int, HttpStatusCode> statusCodeOfRequest = null)
            {
                this._statusCodeOfRequest = statusCodeOfRequest ?? (_ => HttpStatusCode.OK);
            }

            public int RequestCount => Volatile.Read(ref this._requestCount);

            public int MaximumRunningRequestCount => Volatile.Read(ref this._maximumRunningRequestCount);

            public Task FirstRequestReceived => this._firstRequestReceived.Task;

            public void Release()
            {
                this._gate.TrySetResult(true);
            }

            protected override async Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                var requestNumber = Interlocked.Increment(ref this._requestCount);

                var runningRequestCount = Interlocked.Increment(ref this._runningRequestCount);
                InterlockedMax(ref this._maximumRunningRequestCount, runningRequestCount);

                try
                {
                    this._firstRequestReceived.TrySetResult(true);
                    await this._gate.Task.WaitAsync(cancellationToken);

                    var statusCode = this._statusCodeOfRequest(requestNumber);

                    return new HttpResponseMessage(statusCode) { Content = new StringContent(statusCode == HttpStatusCode.OK ? RuleData : string.Empty) };
                }
                finally
                {
                    Interlocked.Decrement(ref this._runningRequestCount);
                }
            }

            private static void InterlockedMax(ref int target, int value)
            {
                int current;
                while ((current = Volatile.Read(ref target)) < value && Interlocked.CompareExchange(ref target, value, current) != current)
                {
                }
            }
        }

        private static CachedHttpRuleProvider CreateCachedHttpRuleProvider(HttpClient httpClient)
        {
            return new CachedHttpRuleProvider(new InMemoryStreamingCacheProvider(ReadMode.ReadToEnd), httpClient);
        }

        private static void AssertRulesAreLoaded(IRuleProvider ruleProvider)
        {
            var domainParser = new DomainParser(ruleProvider);
            Assert.AreEqual("example.co.uk", domainParser.Parse("www.example.co.uk")?.RegistrableDomain);
        }

        [TestMethod]
        public async Task SimpleHttpRuleProvider_SecondCallWhileDownloading_DownloadsOnce()
        {
            var httpMessageHandler = new GatedHttpMessageHandler();
            using var httpClient = new HttpClient(httpMessageHandler);
            using var ruleProvider = new SimpleHttpRuleProvider(httpClient: httpClient);

            var firstBuild = ruleProvider.BuildAsync();
            await httpMessageHandler.FirstRequestReceived;
            var secondBuild = ruleProvider.BuildAsync();

            //The second call waits for the running download
            Assert.IsFalse(secondBuild.IsCompleted);

            httpMessageHandler.Release();
            await Task.WhenAll(firstBuild, secondBuild);

            Assert.AreEqual(1, httpMessageHandler.RequestCount);
            AssertRulesAreLoaded(ruleProvider);
        }

        [TestMethod]
        public async Task SimpleHttpRuleProvider_CallsOneAfterAnother_DownloadEveryTime()
        {
            var httpMessageHandler = new GatedHttpMessageHandler();
            httpMessageHandler.Release();
            using var httpClient = new HttpClient(httpMessageHandler);
            using var ruleProvider = new SimpleHttpRuleProvider(httpClient: httpClient);

            await ruleProvider.BuildAsync();
            await ruleProvider.BuildAsync();

            Assert.AreEqual(2, httpMessageHandler.RequestCount);
        }

        [TestMethod]
        public async Task CachedHttpRuleProvider_SecondCallWhileDownloading_DownloadsOnce()
        {
            var httpMessageHandler = new GatedHttpMessageHandler();
            using var httpClient = new HttpClient(httpMessageHandler);
            var ruleProvider = CreateCachedHttpRuleProvider(httpClient);

            var firstBuild = ruleProvider.BuildAsync();
            await httpMessageHandler.FirstRequestReceived;
            var secondBuild = ruleProvider.BuildAsync();

            Assert.IsFalse(secondBuild.IsCompleted);

            httpMessageHandler.Release();
            await Task.WhenAll(firstBuild, secondBuild);

            Assert.AreEqual(1, httpMessageHandler.RequestCount);
            AssertRulesAreLoaded(ruleProvider);
        }

        /// <summary>
        /// With ignoreCache the caller wants a new download, it is started after the running download
        /// </summary>
        [TestMethod]
        public async Task CachedHttpRuleProvider_SecondCallWithIgnoreCacheWhileDownloading_DownloadsAfterRunningDownload()
        {
            var httpMessageHandler = new GatedHttpMessageHandler();
            using var httpClient = new HttpClient(httpMessageHandler);
            var ruleProvider = CreateCachedHttpRuleProvider(httpClient);

            var firstBuild = ruleProvider.BuildAsync();
            await httpMessageHandler.FirstRequestReceived;
            var secondBuild = ruleProvider.BuildAsync(ignoreCache: true);

            httpMessageHandler.Release();
            await Task.WhenAll(firstBuild, secondBuild);

            Assert.AreEqual(2, httpMessageHandler.RequestCount);
            Assert.AreEqual(1, httpMessageHandler.MaximumRunningRequestCount);
            AssertRulesAreLoaded(ruleProvider);
        }

        /// <summary>
        /// A waiting call gets the exception of the running download, a call after the failed download downloads the list again
        /// </summary>
        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public async Task BuildAsync_RunningDownloadFails_WaitingCallGetsItsException(bool useCachedHttpRuleProvider)
        {
            //The first request fails, the second succeeds
            var httpMessageHandler = new GatedHttpMessageHandler(requestNumber => requestNumber == 1 ? HttpStatusCode.InternalServerError : HttpStatusCode.OK);
            using var httpClient = new HttpClient(httpMessageHandler);
            using var simpleHttpRuleProvider = new SimpleHttpRuleProvider(httpClient: httpClient);
            IRuleProvider ruleProvider = useCachedHttpRuleProvider ? CreateCachedHttpRuleProvider(httpClient) : simpleHttpRuleProvider;

            var firstBuild = ruleProvider.BuildAsync();
            await httpMessageHandler.FirstRequestReceived;
            var secondBuild = ruleProvider.BuildAsync();

            httpMessageHandler.Release();

            var exception = await Assert.ThrowsExactlyAsync<RuleLoadException>(() => firstBuild);
            Assert.AreSame(exception, await Assert.ThrowsExactlyAsync<RuleLoadException>(() => secondBuild));
            Assert.AreEqual(1, httpMessageHandler.RequestCount);

            await ruleProvider.BuildAsync();

            Assert.AreEqual(2, httpMessageHandler.RequestCount);
            AssertRulesAreLoaded(ruleProvider);
        }

        /// <summary>
        /// A cancellation of the running call is not a failure of the download, the waiting call downloads the list itself
        /// </summary>
        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public async Task BuildAsync_RunningCallIsCanceled_WaitingCallDownloads(bool useCachedHttpRuleProvider)
        {
            var httpMessageHandler = new GatedHttpMessageHandler();
            using var httpClient = new HttpClient(httpMessageHandler);
            using var simpleHttpRuleProvider = new SimpleHttpRuleProvider(httpClient: httpClient);
            IRuleProvider ruleProvider = useCachedHttpRuleProvider ? CreateCachedHttpRuleProvider(httpClient) : simpleHttpRuleProvider;

            using var cancellationTokenSource = new CancellationTokenSource();
            var firstBuild = ruleProvider.BuildAsync(cancellationToken: cancellationTokenSource.Token);
            await httpMessageHandler.FirstRequestReceived;
            var secondBuild = ruleProvider.BuildAsync();

            cancellationTokenSource.Cancel();
            await Assert.ThrowsAsync<OperationCanceledException>(() => firstBuild);

            httpMessageHandler.Release();
            await secondBuild;

            Assert.AreEqual(2, httpMessageHandler.RequestCount);
            Assert.AreEqual(1, httpMessageHandler.MaximumRunningRequestCount);
            AssertRulesAreLoaded(ruleProvider);
        }

        /// <summary>
        /// A running download with ignoreCache loads new data, a call with or without ignoreCache uses its result
        /// </summary>
        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public async Task CachedHttpRuleProvider_SecondCallWhileDownloadingWithIgnoreCache_DownloadsOnce(bool ignoreCache)
        {
            var httpMessageHandler = new GatedHttpMessageHandler();
            using var httpClient = new HttpClient(httpMessageHandler);
            var ruleProvider = CreateCachedHttpRuleProvider(httpClient);

            var firstBuild = ruleProvider.BuildAsync(ignoreCache: true);
            await httpMessageHandler.FirstRequestReceived;
            var secondBuild = ruleProvider.BuildAsync(ignoreCache: ignoreCache);

            Assert.IsFalse(secondBuild.IsCompleted);

            httpMessageHandler.Release();
            await Task.WhenAll(firstBuild, secondBuild);

            Assert.AreEqual(1, httpMessageHandler.RequestCount);
            AssertRulesAreLoaded(ruleProvider);
        }

        [TestMethod]
        public async Task BuildAsync_SecondCallWhileDownloading_LogsRunningBuildUsed()
        {
            var httpMessageHandler = new GatedHttpMessageHandler();
            using var httpClient = new HttpClient(httpMessageHandler);
            var logger = LoggerHelper.GetLogger<SimpleHttpRuleProvider>();
            using var ruleProvider = new SimpleHttpRuleProvider(httpClient: httpClient, logger: logger.Object);

            var firstBuild = ruleProvider.BuildAsync();
            await httpMessageHandler.FirstRequestReceived;
            var secondBuild = ruleProvider.BuildAsync();

            httpMessageHandler.Release();
            await Task.WhenAll(firstBuild, secondBuild);

            logger.Verify(x => x.Log(
                Microsoft.Extensions.Logging.LogLevel.Information,
                It.Is<Microsoft.Extensions.Logging.EventId>(id => id.Id == 9 && id.Name == "RunningBuildUsed"),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<Exception>(),
                It.IsAny<Func<It.IsAnyType, Exception, string>>()), Times.Once());
        }

        /// <summary>
        /// The calls that wait for a download that does not finish get its exception, they do not download one after another
        /// </summary>
        [TestMethod]
        [Timeout(60000)]
        [DataRow(false)]
        [DataRow(true)]
        public async Task BuildAsync_RunningDownloadTimesOut_WaitingCallsGetItsException(bool useCachedHttpRuleProvider)
        {
            //The gate is never released, the requests end with the timeout of the HttpClient
            var httpMessageHandler = new GatedHttpMessageHandler();
            using var httpClient = new HttpClient(httpMessageHandler) { Timeout = TimeSpan.FromMilliseconds(500) };
            using var simpleHttpRuleProvider = new SimpleHttpRuleProvider(httpClient: httpClient);
            IRuleProvider ruleProvider = useCachedHttpRuleProvider ? CreateCachedHttpRuleProvider(httpClient) : simpleHttpRuleProvider;

            var firstBuild = ruleProvider.BuildAsync();
            await httpMessageHandler.FirstRequestReceived;
            var waitingBuilds = new[] { ruleProvider.BuildAsync(), ruleProvider.BuildAsync(), ruleProvider.BuildAsync() };

            var exception = await Assert.ThrowsExactlyAsync<RuleLoadException>(() => firstBuild);
            foreach (var waitingBuild in waitingBuilds)
            {
                Assert.AreSame(exception, await Assert.ThrowsExactlyAsync<RuleLoadException>(() => waitingBuild));
            }

            Assert.AreEqual(1, httpMessageHandler.RequestCount);
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public async Task BuildAsync_WaitingCallIsCanceled_RunningDownloadContinues(bool useCachedHttpRuleProvider)
        {
            var httpMessageHandler = new GatedHttpMessageHandler();
            using var httpClient = new HttpClient(httpMessageHandler);
            using var simpleHttpRuleProvider = new SimpleHttpRuleProvider(httpClient: httpClient);
            IRuleProvider ruleProvider = useCachedHttpRuleProvider ? CreateCachedHttpRuleProvider(httpClient) : simpleHttpRuleProvider;

            var firstBuild = ruleProvider.BuildAsync();
            await httpMessageHandler.FirstRequestReceived;

            using var cancellationTokenSource = new CancellationTokenSource();
            var secondBuild = ruleProvider.BuildAsync(cancellationToken: cancellationTokenSource.Token);
            cancellationTokenSource.Cancel();

            await Assert.ThrowsAsync<OperationCanceledException>(() => secondBuild);

            httpMessageHandler.Release();
            await firstBuild;

            Assert.AreEqual(1, httpMessageHandler.RequestCount);
            AssertRulesAreLoaded(ruleProvider);
        }
    }
}
