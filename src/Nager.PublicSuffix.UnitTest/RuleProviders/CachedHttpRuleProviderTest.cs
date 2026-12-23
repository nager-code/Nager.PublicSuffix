using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Nager.PublicSuffix.Exceptions;
using Nager.PublicSuffix.Models;
using Nager.PublicSuffix.RuleParsers;
using Nager.PublicSuffix.RuleProviders;
using Nager.PublicSuffix.RuleProviders.CacheProviders;
using Nager.PublicSuffix.UnitTest.Helpers;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Nager.PublicSuffix.UnitTest.RuleProviders
{
    [TestClass]
    public class CachedHttpRuleProviderTest
    {
        private const string DefaultDataUrl = "https://publicsuffix.org/list/public_suffix_list.dat";

        //The connection is lost in the middle of the list, the data up to this position contains complete rules
        private const int ConnectionLostPosition = 64 * 1024;

        public TestContext TestContext { get; set; }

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

        private static Mock<ICacheProvider> CreateCacheProvider(bool isCacheValid, string cachedData = null)
        {
            var cacheProvider = new Mock<ICacheProvider>();
            cacheProvider.Setup(x => x.IsCacheValidAsync(It.IsAny<CancellationToken>())).ReturnsAsync(isCacheValid);
            cacheProvider.Setup(x => x.GetAsync(It.IsAny<CancellationToken>())).ReturnsAsync(cachedData);
            cacheProvider.Setup(x => x.SetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

            return cacheProvider;
        }

        private static string CreateCachePath()
        {
            //Every test uses its own directory, the default cache file in the temp directory stays untouched
            var cachePath = Path.Combine(Path.GetTempPath(), $"nager-publicsuffix-{Guid.NewGuid():N}");
            Directory.CreateDirectory(cachePath);

            return cachePath;
        }

        [TestMethod]
        public async Task BuildAsync_CacheNotValid_DownloadsRulesAndFillsCache()
        {
            var httpMessageHandler = StubHttpMessageHandler.WithContent(RuleData);
            using var httpClient = new HttpClient(httpMessageHandler);
            var cacheProvider = CreateCacheProvider(isCacheValid: false);

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider.Object, httpClient);
            await ruleProvider.BuildAsync();

            CollectionAssert.AreEqual(new[] { DefaultDataUrl }, httpMessageHandler.RequestUrls);
            cacheProvider.Verify(x => x.SetAsync(RuleData, It.IsAny<CancellationToken>()), Times.Once);
            cacheProvider.Verify(x => x.GetAsync(It.IsAny<CancellationToken>()), Times.Never);

            var domainParser = new DomainParser(ruleProvider);
            Assert.AreEqual("test.co.uk", domainParser.Parse("www.test.co.uk")?.RegistrableDomain);
            Assert.AreEqual("test.blogspot.com", domainParser.Parse("www.test.blogspot.com")?.RegistrableDomain);
        }

        [TestMethod]
        public async Task BuildAsync_CacheValid_UsesCacheWithoutDownload()
        {
            var httpMessageHandler = StubHttpMessageHandler.WithStatusCode(HttpStatusCode.InternalServerError);
            using var httpClient = new HttpClient(httpMessageHandler);
            var cacheProvider = CreateCacheProvider(isCacheValid: true, cachedData: RuleData);

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider.Object, httpClient);
            await ruleProvider.BuildAsync();

            Assert.IsEmpty(httpMessageHandler.RequestUrls);
            cacheProvider.Verify(x => x.SetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);

            var domainParser = new DomainParser(ruleProvider);
            Assert.AreEqual("test.co.uk", domainParser.Parse("www.test.co.uk")?.RegistrableDomain);
        }

        [TestMethod]
        public async Task BuildAsync_IgnoreCache_DownloadsRulesAndFillsCache()
        {
            var httpMessageHandler = StubHttpMessageHandler.WithContent(RuleData);
            using var httpClient = new HttpClient(httpMessageHandler);
            var cacheProvider = CreateCacheProvider(isCacheValid: true, cachedData: "outdated");

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider.Object, httpClient);
            await ruleProvider.BuildAsync(ignoreCache: true);

            Assert.HasCount(1, httpMessageHandler.RequestUrls);
            cacheProvider.Verify(x => x.SetAsync(RuleData, It.IsAny<CancellationToken>()), Times.Once);
            cacheProvider.Verify(x => x.GetAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [TestMethod]
        [DataRow(HttpStatusCode.NotFound)]
        [DataRow(HttpStatusCode.InternalServerError)]
        [DataRow(HttpStatusCode.ServiceUnavailable)]
        public async Task BuildAsync_DownloadFailsWithStatusCode_ThrowsRuleLoadException(HttpStatusCode statusCode)
        {
            var httpMessageHandler = StubHttpMessageHandler.WithStatusCode(statusCode);
            using var httpClient = new HttpClient(httpMessageHandler);
            var cacheProvider = CreateCacheProvider(isCacheValid: false);

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider.Object, httpClient);
            var exception = await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync());

            //The cause must be visible without a logger
            Assert.Contains($"StatusCode:{(int)statusCode}", exception.Message);
            Assert.IsNull(ruleProvider.GetDomainDataStructure());
            cacheProvider.Verify(x => x.SetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [TestMethod]
        public async Task BuildAsync_DownloadFailsWithException_ThrowsRuleLoadException()
        {
            var httpMessageHandler = StubHttpMessageHandler.WithException(new HttpRequestException("No network"));
            using var httpClient = new HttpClient(httpMessageHandler);
            var cacheProvider = CreateCacheProvider(isCacheValid: false);

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider.Object, httpClient);
            var exception = await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync());

            Assert.IsInstanceOfType<HttpRequestException>(exception.InnerException);
            Assert.Contains("No network", exception.Message);
            Assert.IsNull(ruleProvider.GetDomainDataStructure());
            cacheProvider.Verify(x => x.SetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [TestMethod]
        [DataRow(null)]
        [DataRow("")]
        [DataRow("// a cache without a rule")]
        [DataRow("<!DOCTYPE html>\n<html><body>Service Unavailable</body></html>")]
        [DataRow("com\nfoo..bar\n")]
        public async Task BuildAsync_ValidCacheWithUnusableData_DownloadsRules(string cachedData)
        {
            //A cache that was filled with unusable data must not block the provider until the cache expires
            var httpMessageHandler = StubHttpMessageHandler.WithContent(RuleData);
            using var httpClient = new HttpClient(httpMessageHandler);
            var cacheProvider = CreateCacheProvider(isCacheValid: true, cachedData: cachedData);

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider.Object, httpClient);
            await ruleProvider.BuildAsync();

            Assert.HasCount(1, httpMessageHandler.RequestUrls);
            cacheProvider.Verify(x => x.SetAsync(RuleData, It.IsAny<CancellationToken>()), Times.Once);
            Assert.AreEqual("test.co.uk", new DomainParser(ruleProvider).Parse("www.test.co.uk")?.RegistrableDomain);
        }

        [TestMethod]
        [DataRow("")]
        [DataRow("// a response without a rule")]
        [DataRow("<!DOCTYPE html>\n<html><body>Service Unavailable</body></html>")]
        [DataRow("<html>\n<head><title>Login</title></head>\n</html>")]
        [DataRow("{\"error\":\"not found\"}")]
        [DataRow("com\nfoo..bar\n")]
        public async Task BuildAsync_UnusableResponse_IsNotStoredInCache(string content)
        {
            using var httpClient = new HttpClient(StubHttpMessageHandler.WithContent(content));
            var cacheProvider = CreateCacheProvider(isCacheValid: false);

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider.Object, httpClient);
            await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync());

            cacheProvider.Verify(x => x.SetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            Assert.IsNull(ruleProvider.GetDomainDataStructure());
        }

        [TestMethod]
        public async Task BuildAsync_CacheCannotBeWritten_LoadsRules()
        {
            using var httpClient = new HttpClient(StubHttpMessageHandler.WithContent(RuleData));
            var cacheProvider = CreateCacheProvider(isCacheValid: false);
            cacheProvider.Setup(x => x.SetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ThrowsAsync(new IOException("Disk full"));

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider.Object, httpClient);
            await ruleProvider.BuildAsync();

            Assert.AreEqual("test.co.uk", new DomainParser(ruleProvider).Parse("www.test.co.uk")?.RegistrableDomain);
        }

        [TestMethod]
        public async Task BuildAsync_Canceled_ThrowsOperationCanceledException()
        {
            using var httpClient = new HttpClient(StubHttpMessageHandler.WithContent(RuleData));
            var cacheProvider = CreateCacheProvider(isCacheValid: false);
            using var cancellationTokenSource = new CancellationTokenSource();
            cancellationTokenSource.Cancel();

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider.Object, httpClient);
            await Assert.ThrowsAsync<OperationCanceledException>(() => ruleProvider.BuildAsync(cancellationToken: cancellationTokenSource.Token));

            cacheProvider.Verify(x => x.SetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [TestMethod]
        public async Task BuildAsync_DataUrlFromConfiguration_IsUsed()
        {
            var httpMessageHandler = StubHttpMessageHandler.WithContent(RuleData);
            using var httpClient = new HttpClient(httpMessageHandler);
            var cacheProvider = CreateCacheProvider(isCacheValid: false);
            var configuration = ConfigurationHelper.Create("DataUrl", "https://example.com/custom_list.dat");

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider.Object, httpClient, configuration);
            await ruleProvider.BuildAsync();

            CollectionAssert.AreEqual(new[] { "https://example.com/custom_list.dat" }, httpMessageHandler.RequestUrls);
        }

        [TestMethod]
        public async Task BuildAsync_DivisionFilterFromConfiguration_IsUsed()
        {
            using var httpClient = new HttpClient(StubHttpMessageHandler.WithContent(RuleData));
            var cacheProvider = CreateCacheProvider(isCacheValid: false);
            var configuration = ConfigurationHelper.Create("TldRuleDivisionFilter", "ICANNOnly");
            var logger = LoggerHelper.GetLogger<CachedHttpRuleProvider>();

            var ruleProvider = new CachedHttpRuleProvider(logger.Object, configuration, cacheProvider.Object, httpClient);
            await ruleProvider.BuildAsync();

            Assert.AreSame(cacheProvider.Object, ruleProvider.CacheProvider);

            var domainParser = new DomainParser(ruleProvider);
            Assert.AreEqual("blogspot.com", domainParser.Parse("www.test.blogspot.com")?.RegistrableDomain);
        }

        //The LocalFileSystemCacheProvider is a streaming cache, the download is written directly into the cache file
        [TestMethod]
        public async Task BuildAsync_StreamingCache_DownloadsRulesOnlyOnce()
        {
            var cachePath = CreateCachePath();

            try
            {
                var httpMessageHandler = StubHttpMessageHandler.WithContent(RuleData);
                using var httpClient = new HttpClient(httpMessageHandler);
                var cacheProvider = new LocalFileSystemCacheProvider(cachePath: cachePath);

                var ruleProvider1 = new CachedHttpRuleProvider(cacheProvider, httpClient);
                await ruleProvider1.BuildAsync();

                Assert.HasCount(1, httpMessageHandler.RequestUrls);
                Assert.IsTrue(await cacheProvider.IsCacheValidAsync());
                Assert.AreEqual(RuleData, await cacheProvider.GetAsync());

                var ruleProvider2 = new CachedHttpRuleProvider(cacheProvider, httpClient, tldRuleDivisionFilter: TldRuleDivisionFilter.ICANNOnly);
                await ruleProvider2.BuildAsync();

                Assert.HasCount(1, httpMessageHandler.RequestUrls);

                await ruleProvider2.BuildAsync(ignoreCache: true);

                Assert.HasCount(2, httpMessageHandler.RequestUrls);

                Assert.AreEqual("test.blogspot.com", new DomainParser(ruleProvider1).Parse("www.test.blogspot.com")?.RegistrableDomain);
                Assert.AreEqual("blogspot.com", new DomainParser(ruleProvider2).Parse("www.test.blogspot.com")?.RegistrableDomain);

                //Only the cache file is in the directory, no temporary files
                Assert.HasCount(1, Directory.GetFiles(cachePath));
            }
            finally
            {
                Directory.Delete(cachePath, recursive: true);
            }
        }

        [TestMethod]
        public async Task BuildAsync_StreamingCacheWithoutTimeToLive_DownloadsRulesEveryTime()
        {
            var cachePath = CreateCachePath();

            try
            {
                var httpMessageHandler = StubHttpMessageHandler.WithContent(RuleData);
                using var httpClient = new HttpClient(httpMessageHandler);
                var cacheProvider = new LocalFileSystemCacheProvider(cachePath: cachePath, cacheTimeToLive: TimeSpan.Zero);

                var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);

                await ruleProvider.BuildAsync();
                await ruleProvider.BuildAsync();

                Assert.HasCount(2, httpMessageHandler.RequestUrls);
                Assert.AreEqual("test.co.uk", new DomainParser(ruleProvider).Parse("www.test.co.uk")?.RegistrableDomain);
            }
            finally
            {
                Directory.Delete(cachePath, recursive: true);
            }
        }

        [TestMethod]
        public async Task BuildAsync_StreamingCacheDownloadFails_KeepsCacheAndRules()
        {
            var cachePath = CreateCachePath();

            try
            {
                var statusCode = HttpStatusCode.OK;
                using var httpClient = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(statusCode) { Content = new StringContent(RuleData) }));
                var cacheProvider = new LocalFileSystemCacheProvider(cachePath: cachePath);

                var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);
                await ruleProvider.BuildAsync();
                var domainDataStructure = ruleProvider.GetDomainDataStructure();

                statusCode = HttpStatusCode.ServiceUnavailable;

                await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync(ignoreCache: true));
                Assert.AreEqual(RuleData, await cacheProvider.GetAsync());
                Assert.AreSame(domainDataStructure, ruleProvider.GetDomainDataStructure());
                Assert.HasCount(1, Directory.GetFiles(cachePath));
            }
            finally
            {
                Directory.Delete(cachePath, recursive: true);
            }
        }

        [TestMethod]
        [DataRow("")]
        [DataRow("// a response without a rule")]
        [DataRow("<!DOCTYPE html>\n<html><body>Service Unavailable</body></html>")]
        [DataRow("{\"error\":\"not found\"}")]
        [DataRow("com\nfoo..bar\n")]
        public async Task BuildAsync_StreamingCacheUnusableResponse_KeepsCacheAndRules(string content)
        {
            var cachePath = CreateCachePath();

            try
            {
                var responseContent = RuleData;
                using var httpClient = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(responseContent) }));
                var cacheProvider = new LocalFileSystemCacheProvider(cachePath: cachePath);

                var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);
                await ruleProvider.BuildAsync();
                var domainDataStructure = ruleProvider.GetDomainDataStructure();

                responseContent = content;

                await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync(ignoreCache: true));
                Assert.AreEqual(RuleData, await cacheProvider.GetAsync());
                Assert.AreSame(domainDataStructure, ruleProvider.GetDomainDataStructure());
                Assert.HasCount(1, Directory.GetFiles(cachePath));
            }
            finally
            {
                Directory.Delete(cachePath, recursive: true);
            }
        }

        [TestMethod]
        [DataRow("")]
        [DataRow("<!DOCTYPE html>\n<html><body>Service Unavailable</body></html>")]
        public async Task BuildAsync_StreamingCacheUnusableResponse_AsksServerAgain(string content)
        {
            var cachePath = CreateCachePath();

            try
            {
                var responseContent = content;
                var httpMessageHandler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(responseContent) });
                using var httpClient = new HttpClient(httpMessageHandler);
                var cacheProvider = new LocalFileSystemCacheProvider(cachePath: cachePath);

                var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);

                await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync());
                Assert.IsFalse(await cacheProvider.IsCacheValidAsync());
                Assert.IsEmpty(Directory.GetFiles(cachePath));

                //The next call must not be answered with the unusable data
                responseContent = RuleData;

                await ruleProvider.BuildAsync();

                Assert.HasCount(2, httpMessageHandler.RequestUrls);
                Assert.AreEqual(RuleData, await cacheProvider.GetAsync());
                Assert.AreEqual("test.co.uk", new DomainParser(ruleProvider).Parse("www.test.co.uk")?.RegistrableDomain);
            }
            finally
            {
                Directory.Delete(cachePath, recursive: true);
            }
        }

        [TestMethod]
        [DataRow("")]
        [DataRow("<!DOCTYPE html>\n<html><body>Service Unavailable</body></html>")]
        [DataRow("com\nfoo..bar\n")]
        public async Task BuildAsync_StreamingCacheWithUnusableData_DownloadsRules(string cachedData)
        {
            var cachePath = CreateCachePath();

            try
            {
                //A cache file that was written by a previous version without validation
                var cacheProvider = new LocalFileSystemCacheProvider(cachePath: cachePath);
                await cacheProvider.SetAsync(cachedData);
                Assert.IsTrue(await cacheProvider.IsCacheValidAsync());

                var httpMessageHandler = StubHttpMessageHandler.WithContent(RuleData);
                using var httpClient = new HttpClient(httpMessageHandler);

                var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);
                await ruleProvider.BuildAsync();

                Assert.HasCount(1, httpMessageHandler.RequestUrls);
                Assert.AreEqual(RuleData, await cacheProvider.GetAsync());
                Assert.AreEqual("test.co.uk", new DomainParser(ruleProvider).Parse("www.test.co.uk")?.RegistrableDomain);
            }
            finally
            {
                Directory.Delete(cachePath, recursive: true);
            }
        }

        [TestMethod]
        public async Task BuildAsync_StreamingCacheCompleteList_MatchesLocalFile()
        {
            var cachePath = CreateCachePath();

            try
            {
                //The complete list is larger than every buffer, lines are split between the chunks
                var ruleData = await File.ReadAllTextAsync(PublicSuffixListSnapshot.FilePath, this.TestContext.CancellationToken);
                using var httpClient = new HttpClient(StubHttpMessageHandler.WithContent(ruleData));
                var cacheProvider = new LocalFileSystemCacheProvider(cachePath: cachePath);

                var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);
                await ruleProvider.BuildAsync(cancellationToken: this.TestContext.CancellationToken);

                Assert.AreEqual(ruleData, await cacheProvider.GetAsync());
                RuleProviderAssert.HasSameRules(PublicSuffixListSnapshot.RuleProvider, ruleProvider);
            }
            finally
            {
                Directory.Delete(cachePath, recursive: true);
            }
        }

        //A custom cache provider can read the data in any way, the rules must be complete in every case
        [TestMethod]
        [DataRow(ReadMode.ReadToEnd)]
        [DataRow(ReadMode.ReadLine)]
        [DataRow(ReadMode.SingleCharacter)]
        [DataRow(ReadMode.PeekAndRead)]
        [DataRow(ReadMode.PeekAndBlock)]
        [DataRow(ReadMode.PeekAndMemoryBlock)]
        [DataRow(ReadMode.PeekAndSynchronousBlock)]
        [DataRow(ReadMode.SmallBlocks)]
        [DataRow(ReadMode.SynchronousBlocks)]
        [DataRow(ReadMode.OnlyFirstBlock)]
        [DataRow(ReadMode.Nothing)]
        public async Task BuildAsync_CustomStreamingCache_LoadsAllRules(ReadMode readMode)
        {
            var ruleData = await File.ReadAllTextAsync(PublicSuffixListSnapshot.FilePath, this.TestContext.CancellationToken);
            using var httpClient = new HttpClient(StubHttpMessageHandler.WithContent(ruleData));
            var cacheProvider = new InMemoryStreamingCacheProvider(readMode);

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);
            await ruleProvider.BuildAsync(cancellationToken: this.TestContext.CancellationToken);

            RuleProviderAssert.HasSameRules(PublicSuffixListSnapshot.RuleProvider, ruleProvider);

            if (readMode != ReadMode.ReadLine && readMode != ReadMode.OnlyFirstBlock && readMode != ReadMode.Nothing)
            {
                Assert.AreEqual(ruleData, cacheProvider.Data);
            }
        }

        [TestMethod]
        [DataRow(ReadMode.ReadToEnd, "")]
        [DataRow(ReadMode.ReadToEnd, "<!DOCTYPE html>\n<html><body>Service Unavailable</body></html>")]
        [DataRow(ReadMode.ReadLine, "<!DOCTYPE html>\n<html><body>Service Unavailable</body></html>")]
        [DataRow(ReadMode.SingleCharacter, "// a response without a rule")]
        [DataRow(ReadMode.PeekAndRead, "")]
        [DataRow(ReadMode.PeekAndRead, "com\nfoo..bar")]
        [DataRow(ReadMode.PeekAndBlock, "")]
        [DataRow(ReadMode.PeekAndMemoryBlock, "com\nfoo..bar\n")]
        [DataRow(ReadMode.PeekAndSynchronousBlock, "// a response without a rule")]
        [DataRow(ReadMode.SmallBlocks, "com\nfoo..bar\n")]
        [DataRow(ReadMode.SynchronousBlocks, "{\"error\":\"not found\"}")]
        [DataRow(ReadMode.OnlyFirstBlock, "com\nco.uk\nfoo..bar\n")]
        [DataRow(ReadMode.Nothing, "")]
        public async Task BuildAsync_CustomStreamingCacheUnusableResponse_IsNotStoredInCache(ReadMode readMode, string content)
        {
            using var httpClient = new HttpClient(StubHttpMessageHandler.WithContent(content));
            var cacheProvider = new InMemoryStreamingCacheProvider(readMode);

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);
            await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync());

            Assert.IsNull(ruleProvider.GetDomainDataStructure());

            if (readMode != ReadMode.OnlyFirstBlock && readMode != ReadMode.Nothing)
            {
                //The cache provider received an exception instead of the end of the data
                Assert.IsNull(cacheProvider.Data);
            }
        }

        [TestMethod]
        public async Task BuildAsync_StreamingCacheCannotBeWritten_LoadsRules()
        {
            using var httpClient = new HttpClient(StubHttpMessageHandler.WithContent(RuleData));
            var cacheProvider = new InMemoryStreamingCacheProvider(ReadMode.SmallBlocks) { FailOnWrite = true };

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);
            await ruleProvider.BuildAsync();

            Assert.IsNull(cacheProvider.Data);
            Assert.AreEqual("test.co.uk", new DomainParser(ruleProvider).Parse("www.test.co.uk")?.RegistrableDomain);
            Assert.AreEqual("test.blogspot.com", new DomainParser(ruleProvider).Parse("www.test.blogspot.com")?.RegistrableDomain);
        }

        [TestMethod]
        public async Task BuildAsync_StreamingCacheCanceled_ThrowsOperationCanceledException()
        {
            var cachePath = CreateCachePath();

            try
            {
                using var httpClient = new HttpClient(StubHttpMessageHandler.WithContent(RuleData));
                var cacheProvider = new LocalFileSystemCacheProvider(cachePath: cachePath);
                using var cancellationTokenSource = new CancellationTokenSource();
                cancellationTokenSource.Cancel();

                var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);
                await Assert.ThrowsAsync<OperationCanceledException>(() => ruleProvider.BuildAsync(cancellationToken: cancellationTokenSource.Token));

                Assert.IsEmpty(Directory.GetFiles(cachePath));
            }
            finally
            {
                Directory.Delete(cachePath, recursive: true);
            }
        }

        //A connection that is lost during the download is not a failure of the cache, the rules up to that position are incomplete
        [TestMethod]
        public async Task BuildAsync_StreamingCacheConnectionLost_KeepsCacheAndRules()
        {
            var cachePath = CreateCachePath();

            try
            {
                var ruleData = await File.ReadAllBytesAsync(PublicSuffixListSnapshot.FilePath, this.TestContext.CancellationToken);
                var connectionLost = false;
                using var httpClient = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = connectionLost
                        ? new StreamContent(new InterruptedStream(ruleData, ConnectionLostPosition))
                        : new StringContent(RuleData)
                }));
                var cacheProvider = new LocalFileSystemCacheProvider(cachePath: cachePath);

                var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);
                await ruleProvider.BuildAsync();
                var domainDataStructure = ruleProvider.GetDomainDataStructure();

                connectionLost = true;

                var exception = await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync(ignoreCache: true));
                Assert.IsInstanceOfType<IOException>(exception.InnerException);

                Assert.AreEqual(RuleData, await cacheProvider.GetAsync());
                Assert.AreSame(domainDataStructure, ruleProvider.GetDomainDataStructure());
                Assert.HasCount(1, Directory.GetFiles(cachePath));
            }
            finally
            {
                Directory.Delete(cachePath, recursive: true);
            }
        }

        [TestMethod]
        [DataRow(ReadMode.ReadToEnd)]
        [DataRow(ReadMode.ReadLine)]
        [DataRow(ReadMode.SingleCharacter)]
        [DataRow(ReadMode.PeekAndRead)]
        [DataRow(ReadMode.PeekAndBlock)]
        [DataRow(ReadMode.PeekAndMemoryBlock)]
        [DataRow(ReadMode.PeekAndSynchronousBlock)]
        [DataRow(ReadMode.SmallBlocks)]
        [DataRow(ReadMode.SynchronousBlocks)]
        [DataRow(ReadMode.OnlyFirstBlock)]
        [DataRow(ReadMode.Nothing)]
        public async Task BuildAsync_CustomStreamingCacheConnectionLost_IsNotStoredInCache(ReadMode readMode)
        {
            var ruleData = await File.ReadAllBytesAsync(PublicSuffixListSnapshot.FilePath, this.TestContext.CancellationToken);
            using var httpClient = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StreamContent(new InterruptedStream(ruleData, ConnectionLostPosition))
            }));
            var cacheProvider = new InMemoryStreamingCacheProvider(readMode);

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);
            var exception = await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync(cancellationToken: this.TestContext.CancellationToken));
            Assert.IsInstanceOfType<IOException>(exception.InnerException);

            Assert.IsNull(ruleProvider.GetDomainDataStructure());

            if (readMode != ReadMode.OnlyFirstBlock && readMode != ReadMode.Nothing)
            {
                //The cache provider received the exception instead of the end of the data
                Assert.IsNull(cacheProvider.Data);
            }
        }

        [TestMethod]
        [DataRow("com\nuk\nco.uk\nfoo.test")]
        [DataRow("com\r\nuk\r\nco.uk\r\nfoo.test")]
        public async Task BuildAsync_StreamingCacheLastRuleWithoutLineBreak_LoadsRule(string ruleData)
        {
            var cachePath = CreateCachePath();

            try
            {
                using var httpClient = new HttpClient(StubHttpMessageHandler.WithContent(ruleData));
                var cacheProvider = new LocalFileSystemCacheProvider(cachePath: cachePath);

                var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);
                await ruleProvider.BuildAsync();

                Assert.AreEqual(ruleData, await cacheProvider.GetAsync());
                Assert.AreEqual("example.foo.test", new DomainParser(ruleProvider).Parse("www.example.foo.test")?.RegistrableDomain);
            }
            finally
            {
                Directory.Delete(cachePath, recursive: true);
            }
        }

        //Lines that are longer than a chunk of the download are put together from several chunks
        [TestMethod]
        public async Task BuildAsync_StreamingCacheLinesLongerThanChunk_LoadsAllRules()
        {
            var cachePath = CreateCachePath();

            try
            {
                //The comment is longer than a chunk of the response, a rule is at most 253 characters long
                var longRule = string.Join(".", Enumerable.Range(0, 4).Select(i => $"label{i:D3}{new string('x', 50)}")) + "." + new string('y', 9) + ".test";
                var ruleData = $"// {new string('a', 10000)}\ncom\n{longRule}\nco.uk\nuk\n";

                using var httpClient = new HttpClient(StubHttpMessageHandler.WithContent(ruleData));
                var cacheProvider = new LocalFileSystemCacheProvider(cachePath: cachePath);

                var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);
                await ruleProvider.BuildAsync();

                Assert.AreEqual(ruleData, await cacheProvider.GetAsync());

                var expectedRules = new TldRuleParser(TldRuleDivisionFilter.All).ParseRules(ruleData);
                RuleProviderAssert.HasSameRules(new StaticRuleProvider(expectedRules), ruleProvider);
            }
            finally
            {
                Directory.Delete(cachePath, recursive: true);
            }
        }

        //A comment line that is too long is not reported as an invalid rule
        [TestMethod]
        public async Task BuildAsync_StreamingCacheCommentLongerThanMaximum_ReportsLongLine()
        {
            var cachePath = CreateCachePath();

            try
            {
                var ruleData = $"com\n// {new string('a', TldRuleParser.MaximumLineLength)}\nuk\n";

                using var httpClient = new HttpClient(StubHttpMessageHandler.WithContent(ruleData));
                var cacheProvider = new LocalFileSystemCacheProvider(cachePath: cachePath);

                var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);

                var exception = await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync(ignoreCache: true));

                Assert.IsInstanceOfType<FormatException>(exception.InnerException);
                Assert.AreEqual($"The data from {DefaultDataUrl} is not a valid public suffix list. Line is longer than {TldRuleParser.MaximumLineLength} characters", exception.Message);
                Assert.IsEmpty(Directory.GetFiles(cachePath));
            }
            finally
            {
                Directory.Delete(cachePath, recursive: true);
            }
        }

        /// <summary>
        /// A large response is not read up to its end and is not stored in the cache, the cache keeps its content
        /// </summary>
        [TestMethod]
        public async Task BuildAsync_StreamingCacheResponseLargerThanMaximum_KeepsCacheAndRules()
        {
            var cachePath = CreateCachePath();

            try
            {
                GeneratedStream largeResponseStream = null;
                using var httpClient = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = largeResponseStream is null ? new StringContent(RuleData) : new StreamContent(largeResponseStream)
                }));
                var cacheProvider = new LocalFileSystemCacheProvider(cachePath: cachePath);

                var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);
                await ruleProvider.BuildAsync();
                var domainDataStructure = ruleProvider.GetDomainDataStructure();

                largeResponseStream = SimpleHttpRuleProviderTest.CreateLargeResponseStream(64L * 1024 * 1024);

                var exception = await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync(ignoreCache: true));
                Assert.IsInstanceOfType<InvalidDataException>(exception.InnerException);
                Assert.IsLessThan(17L * 1024 * 1024, largeResponseStream.BytesRead);

                Assert.AreEqual(RuleData, await cacheProvider.GetAsync());
                Assert.AreSame(domainDataStructure, ruleProvider.GetDomainDataStructure());
                Assert.HasCount(1, Directory.GetFiles(cachePath));
            }
            finally
            {
                Directory.Delete(cachePath, recursive: true);
            }
        }

        //A cache provider without streaming receives the data as a string, the size of the download is limited too
        [TestMethod]
        public async Task BuildAsync_ResponseLargerThanMaximum_IsNotStoredInCache()
        {
            var largeResponseStream = SimpleHttpRuleProviderTest.CreateLargeResponseStream(64L * 1024 * 1024);
            using var httpClient = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(largeResponseStream) }));
            var cacheProvider = CreateCacheProvider(isCacheValid: false);

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider.Object, httpClient);

            var exception = await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync(ignoreCache: true));
            Assert.IsInstanceOfType<InvalidDataException>(exception.InnerException);
            Assert.IsLessThan(17L * 1024 * 1024, largeResponseStream.BytesRead);

            cacheProvider.Verify(x => x.SetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            Assert.IsNull(ruleProvider.GetDomainDataStructure());
        }

        //A response with an announced length above the limit is not read at all
        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public async Task BuildAsync_AnnouncedLengthLargerThanMaximum_ThrowsRuleLoadException(bool streamingCache)
        {
            var cachePath = CreateCachePath();

            try
            {
                var stream = SimpleHttpRuleProviderTest.CreateLargeResponseStream(1024);
                using var httpClient = new HttpClient(new StubHttpMessageHandler(_ =>
                {
                    var content = new StreamContent(stream);
                    content.Headers.ContentLength = 16 * 1024 * 1024 + 1;

                    return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
                }));
                ICacheProvider cacheProvider = streamingCache
                    ? new LocalFileSystemCacheProvider(cachePath: cachePath)
                    : CreateCacheProvider(isCacheValid: false).Object;

                var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);

                var exception = await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync(ignoreCache: true));
                Assert.IsInstanceOfType<InvalidDataException>(exception.InnerException);
                Assert.AreEqual(0, stream.BytesRead);
                Assert.IsEmpty(Directory.GetFiles(cachePath));
            }
            finally
            {
                Directory.Delete(cachePath, recursive: true);
            }
        }

        //An unknown charset in the content type of the response falls back to UTF-8
        [TestMethod]
        public async Task BuildAsync_StreamingCacheUnknownCharset_ReadsUtf8()
        {
            var cachePath = CreateCachePath();

            try
            {
                const string ruleData = "com\ncn\n公司.cn\nελ\n";

                using var httpClient = new HttpClient(new StubHttpMessageHandler(_ =>
                {
                    var content = new ByteArrayContent(Encoding.UTF8.GetBytes(ruleData));
                    content.Headers.ContentType = MediaTypeHeaderValue.Parse("text/plain; charset=x-unknown-charset");

                    return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
                }));
                var cacheProvider = new LocalFileSystemCacheProvider(cachePath: cachePath);

                var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);
                await ruleProvider.BuildAsync();

                Assert.AreEqual(ruleData, await cacheProvider.GetAsync());

                var expectedRules = new TldRuleParser(TldRuleDivisionFilter.All).ParseRules(ruleData);
                RuleProviderAssert.HasSameRules(new StaticRuleProvider(expectedRules), ruleProvider);
            }
            finally
            {
                Directory.Delete(cachePath, recursive: true);
            }
        }

        //A cache directory that does not exist is a failure of the cache, the downloaded rules are used anyway
        [TestMethod]
        public async Task BuildAsync_StreamingCacheDirectoryDoesNotExist_LoadsRules()
        {
            var cachePath = Path.Combine(Path.GetTempPath(), $"nager-publicsuffix-{Guid.NewGuid():N}");

            using var httpClient = new HttpClient(StubHttpMessageHandler.WithContent(RuleData));
            var cacheProvider = new LocalFileSystemCacheProvider(cachePath: cachePath);

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);
            await ruleProvider.BuildAsync();

            Assert.IsFalse(Directory.Exists(cachePath));
            Assert.IsFalse(await cacheProvider.IsCacheValidAsync());

            var domainParser = new DomainParser(ruleProvider);
            Assert.AreEqual("test.co.uk", domainParser.Parse("www.test.co.uk")?.RegistrableDomain);
            Assert.AreEqual("test.blogspot.com", domainParser.Parse("www.test.blogspot.com")?.RegistrableDomain);
        }

        /// <summary>
        /// Downloads the current list from publicsuffix.org, the only test that requires network access.<para />
        /// Can be excluded with <c>dotnet test --filter "TestCategory!=Integration"</c>
        /// </summary>
        [TestMethod]
        [TestCategory("Integration")]
        public async Task BuildAsync_OfficialDataUrl_DownloadsCurrentList()
        {
            var cachePath = CreateCachePath();

            try
            {
                var logger = LoggerHelper.GetLogger<CachedHttpRuleProvider>();
                using var httpClient = new HttpClient();
                var cacheProvider = new LocalFileSystemCacheProvider(cachePath: cachePath);

                var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient, logger: logger.Object);
                await ruleProvider.BuildAsync();

                Assert.IsTrue(await cacheProvider.IsCacheValidAsync());

                var domainParser = new DomainParser(ruleProvider);
                Assert.AreEqual("example.co.uk", domainParser.Parse("www.example.co.uk")?.RegistrableDomain);
            }
            finally
            {
                Directory.Delete(cachePath, recursive: true);
            }
        }

        private const string CacheFileName = "publicsuffixcache.dat";

        private static StubHttpMessageHandler CreateFailingHttpMessageHandler(string failure)
        {
            return failure switch
            {
                "StatusCode" => StubHttpMessageHandler.WithStatusCode(HttpStatusCode.ServiceUnavailable),
                "Exception" => StubHttpMessageHandler.WithException(new HttpRequestException("No network")),
                "ErrorPage" => StubHttpMessageHandler.WithContent("<!DOCTYPE html>\n<html><body>Service Unavailable</body></html>"),
                "EmptyResponse" => StubHttpMessageHandler.WithContent(string.Empty),
                _ => throw new ArgumentOutOfRangeException(nameof(failure))
            };
        }

        private static void VerifyLog<T>(Mock<Microsoft.Extensions.Logging.ILogger<T>> logger, Microsoft.Extensions.Logging.LogLevel logLevel, string messagePart, Times times)
        {
            logger.Verify(x => x.Log(
                logLevel,
                It.IsAny<Microsoft.Extensions.Logging.EventId>(),
                It.Is<It.IsAnyType>((state, _) => state.ToString().Contains(messagePart)),
                It.IsAny<Exception>(),
                It.IsAny<Func<It.IsAnyType, Exception, string>>()), times);
        }

        /// <summary>
        /// The application starts with an expired cache while the server is not available, an outdated list is better than no list
        /// </summary>
        [TestMethod]
        [DataRow("StatusCode")]
        [DataRow("Exception")]
        [DataRow("ErrorPage")]
        [DataRow("EmptyResponse")]
        public async Task BuildAsync_DownloadFailsAndCacheExpired_UsesExpiredCache(string failure)
        {
            var cachePath = CreateCachePath();

            try
            {
                await File.WriteAllTextAsync(Path.Combine(cachePath, CacheFileName), RuleData, this.TestContext.CancellationToken);

                var httpMessageHandler = CreateFailingHttpMessageHandler(failure);
                using var httpClient = new HttpClient(httpMessageHandler);
                var cacheProvider = new LocalFileSystemCacheProvider(cachePath: cachePath, cacheTimeToLive: TimeSpan.Zero);
                var logger = LoggerHelper.GetLogger<CachedHttpRuleProvider>();

                Assert.IsFalse(await cacheProvider.IsCacheValidAsync());

                var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient, logger: logger.Object);
                await ruleProvider.BuildAsync(cancellationToken: this.TestContext.CancellationToken);

                //The download was tried first
                Assert.HasCount(1, httpMessageHandler.RequestUrls);

                var domainParser = new DomainParser(ruleProvider);
                Assert.AreEqual("test.blogspot.com", domainParser.Parse("www.test.blogspot.com")?.RegistrableDomain);
                Assert.AreEqual("test.co.uk", domainParser.Parse("www.test.co.uk")?.RegistrableDomain);

                //The failure is visible in the log, the cache is unchanged
                VerifyLog(logger, Microsoft.Extensions.Logging.LogLevel.Warning, "expired data of the cache is used", Times.Once());
                VerifyLog(logger, Microsoft.Extensions.Logging.LogLevel.Error, string.Empty, Times.Never());
                Assert.AreEqual(RuleData, await File.ReadAllTextAsync(Path.Combine(cachePath, CacheFileName), this.TestContext.CancellationToken));
                Assert.HasCount(1, Directory.GetFiles(cachePath));
            }
            finally
            {
                Directory.Delete(cachePath, recursive: true);
            }
        }

        [TestMethod]
        public async Task BuildAsync_DownloadFailsAndCacheExpired_NextCallDownloadsAgain()
        {
            var isServerAvailable = false;
            var httpMessageHandler = new StubHttpMessageHandler(_ => isServerAvailable
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("com\nnew.com\n") }
                : new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent(string.Empty) });
            using var httpClient = new HttpClient(httpMessageHandler);

            var cacheProvider = new InMemoryStreamingCacheProvider(ReadMode.ReadToEnd) { IsExpired = true };
            await cacheProvider.SetAsync(RuleData);

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);
            var domainParser = new DomainParser(ruleProvider);

            await ruleProvider.BuildAsync(cancellationToken: this.TestContext.CancellationToken);

            Assert.AreEqual("test.co.uk", domainParser.Parse("www.test.co.uk")?.RegistrableDomain);
            Assert.AreEqual("new.com", domainParser.Parse("test.new.com")?.RegistrableDomain);

            //The cache is still expired, the next call asks the server again and replaces the outdated rules
            isServerAvailable = true;
            await ruleProvider.BuildAsync(cancellationToken: this.TestContext.CancellationToken);

            Assert.HasCount(2, httpMessageHandler.RequestUrls);
            Assert.AreEqual("test.new.com", domainParser.Parse("test.new.com")?.RegistrableDomain);
            Assert.AreEqual("com\nnew.com\n", cacheProvider.Data);
        }

        /// <summary>
        /// A cache provider without streaming can return its expired data too
        /// </summary>
        [TestMethod]
        public async Task BuildAsync_DownloadFailsAndCacheReturnsExpiredData_UsesExpiredCache()
        {
            using var httpClient = new HttpClient(StubHttpMessageHandler.WithStatusCode(HttpStatusCode.ServiceUnavailable));
            var cacheProvider = CreateCacheProvider(isCacheValid: false, cachedData: RuleData);

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider.Object, httpClient);
            await ruleProvider.BuildAsync(cancellationToken: this.TestContext.CancellationToken);

            Assert.AreEqual("test.co.uk", new DomainParser(ruleProvider).Parse("www.test.co.uk")?.RegistrableDomain);
            cacheProvider.Verify(x => x.SetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        /// <summary>
        /// ignoreCache requests a current list, the expired cache is not used
        /// </summary>
        [TestMethod]
        public async Task BuildAsync_DownloadFailsAndCacheExpiredWithIgnoreCache_ThrowsRuleLoadException()
        {
            using var httpClient = new HttpClient(StubHttpMessageHandler.WithStatusCode(HttpStatusCode.ServiceUnavailable));
            var cacheProvider = new InMemoryStreamingCacheProvider(ReadMode.ReadToEnd) { IsExpired = true };
            await cacheProvider.SetAsync(RuleData);

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);
            var exception = await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync(ignoreCache: true));

            Assert.Contains("StatusCode:503", exception.Message);
            Assert.IsNull(ruleProvider.GetDomainDataStructure());
        }

        /// <summary>
        /// With loaded rules the failure of a refresh is reported, the loaded rules are kept and not replaced by the cache
        /// </summary>
        [TestMethod]
        public async Task BuildAsync_DownloadFailsWithLoadedRulesAndCacheExpired_ThrowsRuleLoadException()
        {
            var isServerAvailable = true;
            using var httpClient = new HttpClient(new StubHttpMessageHandler(_ => isServerAvailable
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(RuleData) }
                : new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent(string.Empty) }));

            var cacheProvider = new InMemoryStreamingCacheProvider(ReadMode.ReadToEnd) { IsExpired = true };
            var logger = LoggerHelper.GetLogger<CachedHttpRuleProvider>();

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient, logger: logger.Object);
            await ruleProvider.BuildAsync(cancellationToken: this.TestContext.CancellationToken);
            var domainDataStructure = ruleProvider.GetDomainDataStructure();

            isServerAvailable = false;

            var exception = await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync());

            Assert.Contains("StatusCode:503", exception.Message);
            Assert.AreSame(domainDataStructure, ruleProvider.GetDomainDataStructure());
            Assert.AreEqual(RuleData, cacheProvider.Data);
            VerifyLog(logger, Microsoft.Extensions.Logging.LogLevel.Error, "Failure on download", Times.Once());
        }

        /// <summary>
        /// The log messages have an event id and pass the url as a value, an application can filter them without parsing the text
        /// </summary>
        [TestMethod]
        public async Task BuildAsync_DownloadFails_LogsEventsWithUrl()
        {
            using var httpClient = new HttpClient(StubHttpMessageHandler.WithStatusCode(HttpStatusCode.ServiceUnavailable));
            var cacheProvider = new InMemoryStreamingCacheProvider(ReadMode.ReadToEnd);
            var logger = LoggerHelper.GetLogger<CachedHttpRuleProvider>();

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient, logger: logger.Object);

            await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync(cancellationToken: this.TestContext.CancellationToken));

            VerifyLogEvent(logger, Microsoft.Extensions.Logging.LogLevel.Information, 4, "DownloadStarted", DefaultDataUrl);
            VerifyLogEvent(logger, Microsoft.Extensions.Logging.LogLevel.Error, 5, "DownloadFailed", DefaultDataUrl);
        }

        /// <summary>
        /// The log entry of a failed download contains the exception of the download, not the <see cref="RuleLoadException"/> that reports it
        /// </summary>
        [TestMethod]
        public async Task BuildAsync_DownloadThrows_LogsExceptionOfDownload()
        {
            var downloadException = new HttpRequestException("No network");
            using var httpClient = new HttpClient(StubHttpMessageHandler.WithException(downloadException));
            var cacheProvider = new InMemoryStreamingCacheProvider(ReadMode.ReadToEnd);
            var logger = LoggerHelper.GetLogger<CachedHttpRuleProvider>();

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient, logger: logger.Object);
            var exception = await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync(cancellationToken: this.TestContext.CancellationToken));

            Assert.AreSame(downloadException, exception.InnerException);
            VerifyLoggedException(logger, 5, downloadException);
        }

        [TestMethod]
        public async Task BuildAsync_DownloadThrowsAndCacheExpired_LogsExceptionOfDownload()
        {
            var downloadException = new HttpRequestException("No network");
            using var httpClient = new HttpClient(StubHttpMessageHandler.WithException(downloadException));
            var cacheProvider = new InMemoryStreamingCacheProvider(ReadMode.ReadToEnd) { IsExpired = true };
            await cacheProvider.SetAsync(RuleData);
            var logger = LoggerHelper.GetLogger<CachedHttpRuleProvider>();

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient, logger: logger.Object);
            await ruleProvider.BuildAsync(cancellationToken: this.TestContext.CancellationToken);

            Assert.IsNotNull(ruleProvider.GetDomainDataStructure());
            VerifyLoggedException(logger, 6, downloadException);
        }

        private static void VerifyLoggedException<T>(Mock<Microsoft.Extensions.Logging.ILogger<T>> logger, int eventId, Exception exception)
        {
            logger.Verify(x => x.Log(
                It.IsAny<Microsoft.Extensions.Logging.LogLevel>(),
                It.Is<Microsoft.Extensions.Logging.EventId>(id => id.Id == eventId),
                It.IsAny<It.IsAnyType>(),
                exception,
                It.IsAny<Func<It.IsAnyType, Exception, string>>()), Times.Once());
        }

        private static void VerifyLogEvent<T>(Mock<Microsoft.Extensions.Logging.ILogger<T>> logger, Microsoft.Extensions.Logging.LogLevel logLevel, int eventId, string eventName, string url)
        {
            logger.Verify(x => x.Log(
                logLevel,
                It.Is<Microsoft.Extensions.Logging.EventId>(id => id.Id == eventId && id.Name == eventName),
                It.Is<It.IsAnyType>((state, _) => HasValue(state, "Url", url)),
                It.IsAny<Exception>(),
                It.IsAny<Func<It.IsAnyType, Exception, string>>()), Times.Once());
        }

        private static bool HasValue(object state, string key, string value)
        {
            return state is System.Collections.Generic.IEnumerable<System.Collections.Generic.KeyValuePair<string, object>> values &&
                values.Any(item => item.Key == key && Equals(item.Value, value));
        }

        [TestMethod]
        [DataRow(null)]
        [DataRow("")]
        [DataRow("// a cache without a rule")]
        [DataRow("<!DOCTYPE html>\n<html><body>Service Unavailable</body></html>")]
        [DataRow("com\nfoo..bar\n")]
        public async Task BuildAsync_DownloadFailsAndExpiredCacheUnusable_ThrowsRuleLoadException(string cachedData)
        {
            using var httpClient = new HttpClient(StubHttpMessageHandler.WithStatusCode(HttpStatusCode.ServiceUnavailable));
            var cacheProvider = new InMemoryStreamingCacheProvider(ReadMode.ReadToEnd) { IsExpired = true };
            if (cachedData != null)
            {
                await cacheProvider.SetAsync(cachedData);
            }

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);
            var exception = await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync());

            //The failure of the download is reported, not the content of the cache
            Assert.Contains("StatusCode:503", exception.Message);
            Assert.IsNull(ruleProvider.GetDomainDataStructure());
        }

        /// <summary>
        /// A failure of the cache provider must not hide the failure of the download
        /// </summary>
        [TestMethod]
        public async Task BuildAsync_DownloadFailsAndExpiredCacheThrows_ThrowsRuleLoadExceptionOfDownload()
        {
            using var httpClient = new HttpClient(StubHttpMessageHandler.WithStatusCode(HttpStatusCode.ServiceUnavailable));
            var cacheProvider = new Mock<ICacheProvider>();
            cacheProvider.Setup(x => x.IsCacheValidAsync(It.IsAny<CancellationToken>())).ReturnsAsync(false);
            cacheProvider.Setup(x => x.GetAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("Cache is broken"));

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider.Object, httpClient);
            var exception = await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync());

            Assert.Contains("StatusCode:503", exception.Message);
            Assert.IsNull(ruleProvider.GetDomainDataStructure());
        }

        /// <summary>
        /// The unusable data of a valid cache is not read a second time after the download has failed
        /// </summary>
        [TestMethod]
        public async Task BuildAsync_DownloadFailsAndValidCacheUnusable_ReadsCacheOnlyOnce()
        {
            using var httpClient = new HttpClient(StubHttpMessageHandler.WithStatusCode(HttpStatusCode.ServiceUnavailable));
            var cacheProvider = CreateCacheProvider(isCacheValid: true, cachedData: "<html>");

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider.Object, httpClient);
            await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync());

            cacheProvider.Verify(x => x.GetAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [TestMethod]
        public async Task BuildAsync_CanceledAndCacheExpired_ThrowsOperationCanceledException()
        {
            using var httpClient = new HttpClient(StubHttpMessageHandler.WithContent(RuleData));
            var cacheProvider = new InMemoryStreamingCacheProvider(ReadMode.ReadToEnd) { IsExpired = true };
            await cacheProvider.SetAsync(RuleData);

            using var cancellationTokenSource = new CancellationTokenSource();
            await cancellationTokenSource.CancelAsync();

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);

            //A cancellation is not a failure of the download, the expired cache is not used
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
            var cacheProvider = CreateCacheProvider(isCacheValid: false);

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider.Object, httpClient);

            var stopwatch = Stopwatch.StartNew();
            var exception = await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync());
            stopwatch.Stop();

            //The cause must be visible without a logger
            Assert.IsInstanceOfType<TimeoutException>(exception.InnerException);
            Assert.Contains("timeout of the HttpClient (00:00:00.2500000)", exception.Message);
            Assert.Contains(DefaultDataUrl, exception.Message);

            Assert.IsGreaterThanOrEqualTo(200, stopwatch.ElapsedMilliseconds);
            Assert.IsLessThan(30000, stopwatch.ElapsedMilliseconds);

            Assert.IsTrue(stalledStream.IsDisposed);
            Assert.IsNull(ruleProvider.GetDomainDataStructure());
            cacheProvider.Verify(x => x.SetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [TestMethod]
        [Timeout(60000)]
        public async Task BuildAsync_StreamingCacheDownloadStalls_ThrowsRuleLoadExceptionAfterTimeout()
        {
            var cachePath = CreateCachePath();

            try
            {
                using var httpClient = new HttpClient(CreateStalledHttpMessageHandler(out var stalledStream)) { Timeout = TimeSpan.FromMilliseconds(250) };
                var cacheProvider = new LocalFileSystemCacheProvider(cachePath: cachePath);

                var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);

                var stopwatch = Stopwatch.StartNew();
                var exception = await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync(cancellationToken: this.TestContext.CancellationToken));
                stopwatch.Stop();

                Assert.IsInstanceOfType<TimeoutException>(exception.InnerException);
                Assert.IsLessThan(30000, stopwatch.ElapsedMilliseconds);

                //The connection is closed, neither the incomplete list nor a temporary file stays in the cache
                Assert.IsTrue(stalledStream.IsDisposed);
                Assert.IsNull(ruleProvider.GetDomainDataStructure());
                Assert.IsEmpty(Directory.GetFiles(cachePath));
            }
            finally
            {
                Directory.Delete(cachePath, recursive: true);
            }
        }

        [TestMethod]
        [Timeout(60000)]
        public async Task BuildAsync_DownloadStallsAndCacheExpired_UsesExpiredCache()
        {
            var cachePath = CreateCachePath();

            try
            {
                await File.WriteAllTextAsync(Path.Combine(cachePath, CacheFileName), RuleData, this.TestContext.CancellationToken);

                using var httpClient = new HttpClient(CreateStalledHttpMessageHandler(out _)) { Timeout = TimeSpan.FromMilliseconds(250) };
                var cacheProvider = new LocalFileSystemCacheProvider(cachePath: cachePath, cacheTimeToLive: TimeSpan.Zero);
                var logger = LoggerHelper.GetLogger<CachedHttpRuleProvider>();

                var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient, logger: logger.Object);
                await ruleProvider.BuildAsync(cancellationToken: this.TestContext.CancellationToken);

                var domainParser = new DomainParser(ruleProvider);
                Assert.AreEqual("test.blogspot.com", domainParser.Parse("www.test.blogspot.com")?.RegistrableDomain);
                Assert.AreEqual("test.co.uk", domainParser.Parse("www.test.co.uk")?.RegistrableDomain);

                VerifyLog(logger, Microsoft.Extensions.Logging.LogLevel.Warning, "expired data of the cache is used", Times.Once());
                Assert.AreEqual(RuleData, await File.ReadAllTextAsync(Path.Combine(cachePath, CacheFileName), this.TestContext.CancellationToken));
                Assert.HasCount(1, Directory.GetFiles(cachePath));
            }
            finally
            {
                Directory.Delete(cachePath, recursive: true);
            }
        }

        /// <summary>
        /// A pending read does not observe the cancellation token, the cancellation must end it anyway
        /// </summary>
        [TestMethod]
        [Timeout(60000)]
        [DataRow(false)]
        [DataRow(true)]
        public async Task BuildAsync_DownloadStallsAndCanceled_ThrowsOperationCanceledException(bool streamingCache)
        {
            var cachePath = CreateCachePath();

            try
            {
                await File.WriteAllTextAsync(Path.Combine(cachePath, CacheFileName), RuleData, this.TestContext.CancellationToken);

                using var httpClient = new HttpClient(CreateStalledHttpMessageHandler(out var stalledStream)) { Timeout = Timeout.InfiniteTimeSpan };
                using var cancellationTokenSource = new CancellationTokenSource(TimeSpan.FromMilliseconds(250));

                var cacheProvider = streamingCache
                    ? new LocalFileSystemCacheProvider(cachePath: cachePath, cacheTimeToLive: TimeSpan.Zero)
                    : CreateCacheProvider(isCacheValid: false, cachedData: RuleData).Object;

                var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);

                //A cancellation is not a failure of the download, the expired cache is not used
                await Assert.ThrowsAsync<OperationCanceledException>(() => ruleProvider.BuildAsync(cancellationToken: cancellationTokenSource.Token));

                Assert.IsTrue(stalledStream.IsDisposed);
                Assert.IsNull(ruleProvider.GetDomainDataStructure());
                Assert.HasCount(1, Directory.GetFiles(cachePath));
            }
            finally
            {
                Directory.Delete(cachePath, recursive: true);
            }
        }

        [TestMethod]
        public void Constructor_WithoutCacheProviderOrHttpClient_ThrowsArgumentNullException()
        {
            var cacheProvider = Mock.Of<ICacheProvider>();
            using var httpClient = new HttpClient();

            Assert.AreEqual("cacheProvider", Assert.ThrowsExactly<ArgumentNullException>(() => new CachedHttpRuleProvider(null, httpClient)).ParamName);
            Assert.AreEqual("httpClient", Assert.ThrowsExactly<ArgumentNullException>(() => new CachedHttpRuleProvider(cacheProvider, null)).ParamName);

            //Constructor for the dependency injection
            var logger = LoggerHelper.GetLogger<CachedHttpRuleProvider>().Object;
            var configuration = ConfigurationHelper.Create("Nager:PublicSuffix:DataUrl", "https://example.com/list.dat");

            Assert.AreEqual("logger", Assert.ThrowsExactly<ArgumentNullException>(() => new CachedHttpRuleProvider(null, configuration, cacheProvider, httpClient)).ParamName);
            Assert.AreEqual("cacheProvider", Assert.ThrowsExactly<ArgumentNullException>(() => new CachedHttpRuleProvider(logger, configuration, null, httpClient)).ParamName);
            Assert.AreEqual("httpClient", Assert.ThrowsExactly<ArgumentNullException>(() => new CachedHttpRuleProvider(logger, configuration, cacheProvider, null)).ParamName);
        }
    }
}
