using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nager.PublicSuffix.Exceptions;
using Nager.PublicSuffix.RuleProviders;
using Nager.PublicSuffix.RuleProviders.CacheProviders;
using Nager.PublicSuffix.UnitTest.Helpers;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;

namespace Nager.PublicSuffix.UnitTest.RuleProviders
{
    /// <summary>
    /// Conditional requests of the <see cref="CachedHttpRuleProvider"/> after the cache has expired (If-None-Match, If-Modified-Since)
    /// </summary>
    [TestClass]
    public class CachedHttpRuleProviderRevalidationTest
    {
        //The rule example.cached is only part of the data of the cache, the rule example.downloaded only of the download
        private const string CachedRuleData = "com\nuk\nco.uk\nexample.cached\n";
        private const string DownloadedRuleData = "com\nuk\nco.uk\nexample.downloaded\n";

        private static readonly DateTimeOffset CachedLastModified = new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);
        private static readonly CacheValidators CachedValidators = new CacheValidators("\"v1\"", CachedLastModified);

        /// <summary>
        /// A cache in memory that stores the validators
        /// </summary>
        private sealed class InMemoryRevalidatingCacheProvider : IRevalidatingCacheProvider
        {
            public string Data { get; set; }

            public CacheValidators Validators { get; set; }

            public bool IsExpired { get; set; }

            /// <summary>
            /// Another writer has replaced the data, the validators do not belong to it anymore
            /// </summary>
            public bool IsReplacedBeforeRenew { get; set; }

            public int RenewCount { get; private set; }

            public bool IsCacheValid()
            {
                return this.Data != null && !this.IsExpired;
            }

            public Task<string> GetAsync()
            {
                return Task.FromResult(this.IsCacheValid() ? this.Data : null);
            }

            public Task SetAsync(string data)
            {
                this.Store(data, null);
                return Task.CompletedTask;
            }

            public Task<TextReader> GetReaderAsync()
            {
                return Task.FromResult<TextReader>(this.Data == null ? null : new StringReader(this.Data));
            }

            public async Task SetAsync(TextReader data, CancellationToken cancellationToken = default)
            {
                this.Store(await data.ReadToEndAsync(cancellationToken), null);
            }

            public async Task SetAsync(TextReader data, CacheValidators validators, CancellationToken cancellationToken = default)
            {
                this.Store(await data.ReadToEndAsync(cancellationToken), validators);
            }

            public Task<CacheValidators> GetValidatorsAsync(CancellationToken cancellationToken = default)
            {
                return Task.FromResult(this.Data == null ? null : this.Validators);
            }

            public Task<bool> RenewAsync(CacheValidators validators, CancellationToken cancellationToken = default)
            {
                if (this.IsReplacedBeforeRenew || !validators.Equals(this.Validators))
                {
                    return Task.FromResult(false);
                }

                this.RenewCount++;
                this.IsExpired = false;

                return Task.FromResult(true);
            }

            private void Store(string data, CacheValidators validators)
            {
                this.Data = data;
                this.Validators = validators;
                this.IsExpired = false;
            }
        }

        /// <summary>
        /// The content of a 304 response must not be read
        /// </summary>
        private sealed class UnreadableStream : MemoryStream
        {
            public override int Read(byte[] buffer, int offset, int count)
            {
                throw new InvalidOperationException("The content of the response must not be read");
            }

            public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            {
                throw new InvalidOperationException("The content of the response must not be read");
            }

            public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            {
                throw new InvalidOperationException("The content of the response must not be read");
            }
        }

        /// <summary>
        /// The conditional headers of a request
        /// </summary>
        private sealed record ReceivedRequest(string IfNoneMatch, DateTimeOffset? IfModifiedSince)
        {
            public bool IsConditional => this.IfNoneMatch != null || this.IfModifiedSince != null;
        }

        /// <summary>
        /// A server that answers a conditional request with 304 if <paramref name="isUnchanged"/> is true
        /// </summary>
        private static StubHttpMessageHandler CreateServer(List<ReceivedRequest> receivedRequests, bool isUnchanged, HttpResponseMessage responseOfDownload = null)
        {
            return new StubHttpMessageHandler(request =>
            {
                var ifNoneMatch = request.Headers.IfNoneMatch.Count == 0 ? null : string.Join(", ", request.Headers.IfNoneMatch);
                var receivedRequest = new ReceivedRequest(ifNoneMatch, request.Headers.IfModifiedSince);
                receivedRequests.Add(receivedRequest);

                if (receivedRequest.IsConditional && isUnchanged)
                {
                    return new HttpResponseMessage(HttpStatusCode.NotModified) { Content = new StreamContent(new UnreadableStream()) };
                }

                return responseOfDownload ?? CreateResponse(DownloadedRuleData, "\"v2\"", new DateTimeOffset(2026, 12, 9, 8, 0, 0, TimeSpan.Zero));
            });
        }

        private static HttpResponseMessage CreateResponse(string content, string entityTag, DateTimeOffset? lastModified)
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(content) };

            if (entityTag != null)
            {
                response.Headers.ETag = EntityTagHeaderValue.Parse(entityTag);
            }

            response.Content.Headers.LastModified = lastModified;

            return response;
        }

        private static InMemoryRevalidatingCacheProvider CreateExpiredCache(string data = CachedRuleData)
        {
            return new InMemoryRevalidatingCacheProvider { Data = data, Validators = CachedValidators, IsExpired = true };
        }

        private static string GetRegistrableDomain(IRuleProvider ruleProvider, string domain)
        {
            return new DomainParser(ruleProvider).Parse(domain)?.RegistrableDomain;
        }

        [TestMethod]
        public async Task BuildAsync_ExpiredCacheAndListUnchanged_UsesCacheWithoutDownload()
        {
            var receivedRequests = new List<ReceivedRequest>();
            using var httpClient = new HttpClient(CreateServer(receivedRequests, isUnchanged: true));
            var cacheProvider = CreateExpiredCache();

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);
            await ruleProvider.BuildAsync();

            //One conditional request with both validators
            CollectionAssert.AreEqual(new[] { new ReceivedRequest("\"v1\"", CachedLastModified) }, receivedRequests);

            //The expiration of the cache starts again, the rules are built with the data of the cache
            Assert.AreEqual(1, cacheProvider.RenewCount);
            Assert.IsTrue(cacheProvider.IsCacheValid());
            Assert.AreEqual(CachedRuleData, cacheProvider.Data);
            Assert.AreEqual("test.example.cached", GetRegistrableDomain(ruleProvider, "www.test.example.cached"));
            Assert.AreEqual("example.co.uk", GetRegistrableDomain(ruleProvider, "www.example.co.uk"));
        }

        [TestMethod]
        public async Task BuildAsync_ExpiredCacheAndListChanged_DownloadsListAndStoresValidators()
        {
            var receivedRequests = new List<ReceivedRequest>();
            using var httpClient = new HttpClient(CreateServer(receivedRequests, isUnchanged: false));
            var cacheProvider = CreateExpiredCache();

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);
            await ruleProvider.BuildAsync();

            CollectionAssert.AreEqual(new[] { new ReceivedRequest("\"v1\"", CachedLastModified) }, receivedRequests);

            Assert.AreEqual(0, cacheProvider.RenewCount);
            Assert.AreEqual(DownloadedRuleData, cacheProvider.Data);
            Assert.AreEqual(new CacheValidators("\"v2\"", new DateTimeOffset(2026, 12, 9, 8, 0, 0, TimeSpan.Zero)), cacheProvider.Validators);
            Assert.AreEqual("test.example.downloaded", GetRegistrableDomain(ruleProvider, "www.test.example.downloaded"));
        }

        [TestMethod]
        [DataRow("\"v2\"", true)]
        [DataRow("W/\"v2\"", false)]
        [DataRow(null, true)]
        public async Task BuildAsync_EmptyCache_SendsNoValidatorsAndStoresValidatorsOfResponse(string entityTag, bool withLastModified)
        {
            var lastModified = withLastModified ? new DateTimeOffset(2026, 12, 9, 8, 0, 0, TimeSpan.Zero) : (DateTimeOffset?)null;
            var receivedRequests = new List<ReceivedRequest>();
            using var httpClient = new HttpClient(CreateServer(receivedRequests, isUnchanged: true, CreateResponse(DownloadedRuleData, entityTag, lastModified)));
            var cacheProvider = new InMemoryRevalidatingCacheProvider();

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);
            await ruleProvider.BuildAsync();

            CollectionAssert.AreEqual(new[] { new ReceivedRequest(null, null) }, receivedRequests);
            Assert.AreEqual(DownloadedRuleData, cacheProvider.Data);
            Assert.AreEqual(new CacheValidators(entityTag, lastModified), cacheProvider.Validators);
        }

        [TestMethod]
        public async Task BuildAsync_ResponseWithoutValidators_StoresDataWithoutValidators()
        {
            var receivedRequests = new List<ReceivedRequest>();
            using var httpClient = new HttpClient(CreateServer(receivedRequests, isUnchanged: false, CreateResponse(DownloadedRuleData, null, null)));
            var cacheProvider = CreateExpiredCache();

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);
            await ruleProvider.BuildAsync();

            Assert.AreEqual(DownloadedRuleData, cacheProvider.Data);
            Assert.IsNull(cacheProvider.Validators);
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public async Task BuildAsync_IgnoreCache_SendsNoValidators(bool isExpired)
        {
            var receivedRequests = new List<ReceivedRequest>();
            using var httpClient = new HttpClient(CreateServer(receivedRequests, isUnchanged: true));
            var cacheProvider = CreateExpiredCache();
            cacheProvider.IsExpired = isExpired;

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);
            await ruleProvider.BuildAsync(ignoreCache: true);

            CollectionAssert.AreEqual(new[] { new ReceivedRequest(null, null) }, receivedRequests);
            Assert.AreEqual(DownloadedRuleData, cacheProvider.Data);
        }

        [TestMethod]
        public async Task BuildAsync_ValidCache_SendsNoRequest()
        {
            var receivedRequests = new List<ReceivedRequest>();
            using var httpClient = new HttpClient(CreateServer(receivedRequests, isUnchanged: true));
            var cacheProvider = CreateExpiredCache();
            cacheProvider.IsExpired = false;

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);
            await ruleProvider.BuildAsync();

            Assert.IsEmpty(receivedRequests);
            Assert.AreEqual(0, cacheProvider.RenewCount);
        }

        /// <summary>
        /// The server confirms the data of the cache, but the data cannot be used: the list is downloaded without validators
        /// </summary>
        [TestMethod]
        [DataRow("<html><body>Error</body></html>")]
        [DataRow("// only a comment\n")]
        public async Task BuildAsync_ListUnchangedButCacheUnusable_DownloadsList(string cachedData)
        {
            var receivedRequests = new List<ReceivedRequest>();
            using var httpClient = new HttpClient(CreateServer(receivedRequests, isUnchanged: true));
            var cacheProvider = CreateExpiredCache(cachedData);

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);
            await ruleProvider.BuildAsync();

            CollectionAssert.AreEqual(new[] { new ReceivedRequest("\"v1\"", CachedLastModified), new ReceivedRequest(null, null) }, receivedRequests);
            Assert.AreEqual(DownloadedRuleData, cacheProvider.Data);
            Assert.AreEqual("test.example.downloaded", GetRegistrableDomain(ruleProvider, "www.test.example.downloaded"));
        }

        /// <summary>
        /// Another writer has replaced the data of the cache after the validators were read, the confirmation of the server does not apply to it
        /// </summary>
        [TestMethod]
        public async Task BuildAsync_ListUnchangedButCacheReplaced_DownloadsList()
        {
            var receivedRequests = new List<ReceivedRequest>();
            using var httpClient = new HttpClient(CreateServer(receivedRequests, isUnchanged: true));
            var cacheProvider = CreateExpiredCache();
            cacheProvider.IsReplacedBeforeRenew = true;

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);
            await ruleProvider.BuildAsync();

            Assert.HasCount(2, receivedRequests);
            Assert.IsFalse(receivedRequests[1].IsConditional);
            Assert.AreEqual("test.example.downloaded", GetRegistrableDomain(ruleProvider, "www.test.example.downloaded"));
        }

        /// <summary>
        /// A 304 without validators is not a confirmation of the cache, it is an error like any other status code
        /// </summary>
        [TestMethod]
        public async Task BuildAsync_NotModifiedWithoutValidators_ThrowsRuleLoadException()
        {
            var httpMessageHandler = StubHttpMessageHandler.WithStatusCode(HttpStatusCode.NotModified);
            using var httpClient = new HttpClient(httpMessageHandler);
            var cacheProvider = new InMemoryRevalidatingCacheProvider();

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);

            await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync());
            Assert.IsNull(ruleProvider.GetDomainDataStructure());
            Assert.AreEqual(0, cacheProvider.RenewCount);
        }

        [TestMethod]
        public async Task BuildAsync_ConditionalRequestFails_UsesExpiredCache()
        {
            using var httpClient = new HttpClient(StubHttpMessageHandler.WithStatusCode(HttpStatusCode.InternalServerError));
            var cacheProvider = CreateExpiredCache();

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);
            await ruleProvider.BuildAsync();

            //The expired data is used, the cache is not renewed
            Assert.AreEqual("test.example.cached", GetRegistrableDomain(ruleProvider, "www.test.example.cached"));
            Assert.AreEqual(0, cacheProvider.RenewCount);
            Assert.IsFalse(cacheProvider.IsCacheValid());
        }

        /// <summary>
        /// The complete flow with the cache file: download with validators, expiration, conditional request
        /// </summary>
        [TestMethod]
        public async Task BuildAsync_LocalFileSystemCache_SecondDownloadIsConditional()
        {
            var cachePath = Path.Combine(Path.GetTempPath(), $"nager-publicsuffix-{Guid.NewGuid():N}");
            Directory.CreateDirectory(cachePath);

            try
            {
                var receivedRequests = new List<ReceivedRequest>();
                var isUnchanged = false;
                using var httpClient = new HttpClient(new StubHttpMessageHandler(request =>
                {
                    var ifNoneMatch = request.Headers.IfNoneMatch.Count == 0 ? null : string.Join(", ", request.Headers.IfNoneMatch);
                    receivedRequests.Add(new ReceivedRequest(ifNoneMatch, request.Headers.IfModifiedSince));

                    if (isUnchanged && ifNoneMatch == "\"v2\"")
                    {
                        return new HttpResponseMessage(HttpStatusCode.NotModified) { Content = new StreamContent(new UnreadableStream()) };
                    }

                    return CreateResponse(DownloadedRuleData, "\"v2\"", new DateTimeOffset(2026, 12, 9, 8, 0, 0, TimeSpan.Zero));
                }));

                var cacheProvider = new LocalFileSystemCacheProvider(cachePath: cachePath);
                var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);

                await ruleProvider.BuildAsync();
                Assert.IsTrue(File.Exists(cacheProvider.ValidatorsFilePath));

                //The cache expires, the server has the same list
                File.SetLastWriteTimeUtc(cacheProvider.CacheFilePath, DateTime.UtcNow.AddDays(-2));
                Assert.IsFalse(cacheProvider.IsCacheValid());
                isUnchanged = true;

                var secondRuleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);
                await secondRuleProvider.BuildAsync();

                Assert.HasCount(2, receivedRequests);
                Assert.IsFalse(receivedRequests[0].IsConditional);
                Assert.AreEqual(new ReceivedRequest("\"v2\"", new DateTimeOffset(2026, 12, 9, 8, 0, 0, TimeSpan.Zero)), receivedRequests[1]);

                Assert.IsTrue(cacheProvider.IsCacheValid());
                Assert.AreEqual("test.example.downloaded", GetRegistrableDomain(secondRuleProvider, "www.test.example.downloaded"));
            }
            finally
            {
                Directory.Delete(cachePath, recursive: true);
            }
        }
    }
}
