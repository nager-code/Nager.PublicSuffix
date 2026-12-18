using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nager.PublicSuffix.RuleProviders;
using Nager.PublicSuffix.RuleProviders.CacheProviders;
using Nager.PublicSuffix.UnitTest.Helpers;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Nager.PublicSuffix.UnitTest.RuleProviders
{
    /// <summary>
    /// The cancellation token of BuildAsync reaches the cache provider of the <see cref="CachedHttpRuleProvider"/>
    /// </summary>
    [TestClass]
    public class CacheProviderCancellationTest
    {
        private const string RuleData = "com\nuk\nco.uk\n";

        public enum BlockingMethod
        {
            None,
            IsCacheValidAsync,
            GetAsync,
            GetReaderAsync
        }

        /// <summary>
        /// Records the cancellation token of every call, a method can wait until its token is canceled
        /// </summary>
        private class RecordingCacheProvider : ICacheProvider
        {
            private readonly BlockingMethod _blockingMethod;
            private readonly TaskCompletionSource<bool> _blockingCallStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            public RecordingCacheProvider(string data, BlockingMethod blockingMethod)
            {
                this.Data = data;
                this._blockingMethod = blockingMethod;
            }

            public string Data { get; protected set; }

            public List<(string Method, CancellationToken CancellationToken)> Calls { get; } = new List<(string Method, CancellationToken CancellationToken)>();

            public Task BlockingCallStarted => this._blockingCallStarted.Task;

            protected async Task RecordAsync(string method, CancellationToken cancellationToken)
            {
                this.Calls.Add((method, cancellationToken));

                if (method == this._blockingMethod.ToString())
                {
                    this._blockingCallStarted.TrySetResult(true);
                    await Task.Delay(Timeout.Infinite, cancellationToken);
                }
            }

            public async Task<bool> IsCacheValidAsync(CancellationToken cancellationToken = default)
            {
                await this.RecordAsync(nameof(this.IsCacheValidAsync), cancellationToken);

                return this.Data != null;
            }

            public async Task<string> GetAsync(CancellationToken cancellationToken = default)
            {
                await this.RecordAsync(nameof(this.GetAsync), cancellationToken);

                return this.Data;
            }

            public async Task SetAsync(string data, CancellationToken cancellationToken = default)
            {
                await this.RecordAsync("SetAsync(string)", cancellationToken);

                this.Data = data;
            }
        }

        private sealed class RecordingStreamingCacheProvider : RecordingCacheProvider, IStreamingCacheProvider
        {
            public RecordingStreamingCacheProvider(string data, BlockingMethod blockingMethod)
                : base(data, blockingMethod)
            {
            }

            public async Task<TextReader> GetReaderAsync(CancellationToken cancellationToken = default)
            {
                await this.RecordAsync(nameof(this.GetReaderAsync), cancellationToken);

                return this.Data == null ? null : new StringReader(this.Data);
            }

            public async Task SetAsync(TextReader data, CancellationToken cancellationToken = default)
            {
                await this.RecordAsync("SetAsync(TextReader)", cancellationToken);

                this.Data = await data.ReadToEndAsync(cancellationToken);
            }
        }

        private static RecordingCacheProvider CreateCacheProvider(bool streaming, string data, BlockingMethod blockingMethod = BlockingMethod.None)
        {
            return streaming ? new RecordingStreamingCacheProvider(data, blockingMethod) : new RecordingCacheProvider(data, blockingMethod);
        }

        [TestMethod]
        [DataRow(false, "GetAsync")]
        [DataRow(true, "GetReaderAsync")]
        public async Task BuildAsync_ValidCache_TokenReachesCacheProvider(bool streaming, string readMethod)
        {
            var cacheProvider = CreateCacheProvider(streaming, RuleData);
            var httpMessageHandler = StubHttpMessageHandler.WithContent(RuleData);
            using var httpClient = new HttpClient(httpMessageHandler);
            using var cancellationTokenSource = new CancellationTokenSource();

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);
            await ruleProvider.BuildAsync(cancellationToken: cancellationTokenSource.Token);

            CollectionAssert.AreEqual(new[] { "IsCacheValidAsync", readMethod }, cacheProvider.Calls.Select(call => call.Method).ToArray());
            foreach (var call in cacheProvider.Calls)
            {
                Assert.AreEqual(cancellationTokenSource.Token, call.CancellationToken, call.Method);
            }

            Assert.IsEmpty(httpMessageHandler.RequestUrls);
        }

        [TestMethod]
        public async Task BuildAsync_Download_TokenReachesSetAsync()
        {
            var cacheProvider = CreateCacheProvider(streaming: false, data: null);
            using var httpClient = new HttpClient(StubHttpMessageHandler.WithContent(RuleData));
            using var cancellationTokenSource = new CancellationTokenSource();

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);
            await ruleProvider.BuildAsync(cancellationToken: cancellationTokenSource.Token);

            var setCall = cacheProvider.Calls.Single(call => call.Method == "SetAsync(string)");
            Assert.AreEqual(cancellationTokenSource.Token, setCall.CancellationToken);
            Assert.AreEqual(RuleData, cacheProvider.Data);
        }

        /// <summary>
        /// A canceled read of the cache is not an unusable cache, no download is started
        /// </summary>
        [TestMethod]
        [DataRow(false, BlockingMethod.IsCacheValidAsync)]
        [DataRow(false, BlockingMethod.GetAsync)]
        [DataRow(true, BlockingMethod.IsCacheValidAsync)]
        [DataRow(true, BlockingMethod.GetReaderAsync)]
        public async Task BuildAsync_CanceledWhileCacheIsRead_ThrowsOperationCanceledExceptionWithoutDownload(bool streaming, BlockingMethod blockingMethod)
        {
            var cacheProvider = CreateCacheProvider(streaming, RuleData, blockingMethod);
            var httpMessageHandler = StubHttpMessageHandler.WithContent(RuleData);
            using var httpClient = new HttpClient(httpMessageHandler);
            using var cancellationTokenSource = new CancellationTokenSource();

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);
            var buildTask = ruleProvider.BuildAsync(cancellationToken: cancellationTokenSource.Token);

            await cacheProvider.BlockingCallStarted;
            cancellationTokenSource.Cancel();

            await Assert.ThrowsAsync<OperationCanceledException>(() => buildTask);

            Assert.IsEmpty(httpMessageHandler.RequestUrls);
            Assert.IsNull(ruleProvider.GetDomainDataStructure());
        }
    }
}
