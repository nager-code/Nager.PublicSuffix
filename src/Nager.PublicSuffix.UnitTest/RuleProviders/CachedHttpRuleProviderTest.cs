using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Nager.PublicSuffix.RuleProviders;
using Nager.PublicSuffix.RuleProviders.CacheProviders;
using Nager.PublicSuffix.UnitTest.Helpers;
using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;

namespace Nager.PublicSuffix.UnitTest.RuleProviders
{
    [TestClass]
    public class CachedHttpRuleProviderTest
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

        private static Mock<ICacheProvider> CreateCacheProvider(bool isCacheValid, string cachedData = null)
        {
            var cacheProvider = new Mock<ICacheProvider>();
            cacheProvider.Setup(x => x.IsCacheValid()).Returns(isCacheValid);
            cacheProvider.Setup(x => x.GetAsync()).ReturnsAsync(cachedData);
            cacheProvider.Setup(x => x.SetAsync(It.IsAny<string>())).Returns(Task.CompletedTask);

            return cacheProvider;
        }

        [TestMethod]
        public async Task BuildAsync_CacheNotValid_DownloadsRulesAndFillsCache()
        {
            var httpMessageHandler = StubHttpMessageHandler.WithContent(RuleData);
            using var httpClient = new HttpClient(httpMessageHandler);
            var cacheProvider = CreateCacheProvider(isCacheValid: false);

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider.Object, httpClient);
            var buildSuccessful = await ruleProvider.BuildAsync();

            Assert.IsTrue(buildSuccessful);
            CollectionAssert.AreEqual(new[] { DefaultDataUrl }, httpMessageHandler.RequestUrls);
            cacheProvider.Verify(x => x.SetAsync(RuleData), Times.Once);
            cacheProvider.Verify(x => x.GetAsync(), Times.Never);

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
            var buildSuccessful = await ruleProvider.BuildAsync();

            Assert.IsTrue(buildSuccessful);
            Assert.IsEmpty(httpMessageHandler.RequestUrls);
            cacheProvider.Verify(x => x.SetAsync(It.IsAny<string>()), Times.Never);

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
            var buildSuccessful = await ruleProvider.BuildAsync(ignoreCache: true);

            Assert.IsTrue(buildSuccessful);
            Assert.HasCount(1, httpMessageHandler.RequestUrls);
            cacheProvider.Verify(x => x.SetAsync(RuleData), Times.Once);
            cacheProvider.Verify(x => x.GetAsync(), Times.Never);
        }

        [TestMethod]
        [DataRow(HttpStatusCode.NotFound)]
        [DataRow(HttpStatusCode.InternalServerError)]
        [DataRow(HttpStatusCode.ServiceUnavailable)]
        public async Task BuildAsync_DownloadFailsWithStatusCode_ReturnsFalse(HttpStatusCode statusCode)
        {
            var httpMessageHandler = StubHttpMessageHandler.WithStatusCode(statusCode);
            using var httpClient = new HttpClient(httpMessageHandler);
            var cacheProvider = CreateCacheProvider(isCacheValid: false);

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider.Object, httpClient);
            var buildSuccessful = await ruleProvider.BuildAsync();

            Assert.IsFalse(buildSuccessful);
            Assert.IsNull(ruleProvider.GetDomainDataStructure());
            cacheProvider.Verify(x => x.SetAsync(It.IsAny<string>()), Times.Never);
        }

        [TestMethod]
        public async Task BuildAsync_DownloadFailsWithException_ReturnsFalse()
        {
            var httpMessageHandler = StubHttpMessageHandler.WithException(new HttpRequestException("No network"));
            using var httpClient = new HttpClient(httpMessageHandler);
            var cacheProvider = CreateCacheProvider(isCacheValid: false);

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider.Object, httpClient);
            var buildSuccessful = await ruleProvider.BuildAsync();

            Assert.IsFalse(buildSuccessful);
            Assert.IsNull(ruleProvider.GetDomainDataStructure());
            cacheProvider.Verify(x => x.SetAsync(It.IsAny<string>()), Times.Never);
        }

        [TestMethod]
        public async Task BuildAsync_EmptyCache_ReturnsFalse()
        {
            using var httpClient = new HttpClient(StubHttpMessageHandler.WithContent(RuleData));
            var cacheProvider = CreateCacheProvider(isCacheValid: true, cachedData: null);

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider.Object, httpClient);
            var buildSuccessful = await ruleProvider.BuildAsync();

            Assert.IsFalse(buildSuccessful);
            Assert.IsNull(ruleProvider.GetDomainDataStructure());
        }

        [TestMethod]
        public async Task BuildAsync_DataUrlFromConfiguration_IsUsed()
        {
            var httpMessageHandler = StubHttpMessageHandler.WithContent(RuleData);
            using var httpClient = new HttpClient(httpMessageHandler);
            var cacheProvider = CreateCacheProvider(isCacheValid: false);
            var configuration = ConfigurationHelper.Create("DataUrl", "https://example.com/custom_list.dat");

            var ruleProvider = new CachedHttpRuleProvider(cacheProvider.Object, httpClient, configuration);
            var buildSuccessful = await ruleProvider.BuildAsync();

            Assert.IsTrue(buildSuccessful);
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
            var buildSuccessful = await ruleProvider.BuildAsync();

            Assert.IsTrue(buildSuccessful);
            Assert.AreSame(cacheProvider.Object, ruleProvider.CacheProvider);

            var domainParser = new DomainParser(ruleProvider);
            Assert.AreEqual("blogspot.com", domainParser.Parse("www.test.blogspot.com")?.RegistrableDomain);
        }

        /// <summary>
        /// Downloads the current list from publicsuffix.org, the only test that requires network access.<para />
        /// Can be excluded with <c>dotnet test --filter "TestCategory!=Integration"</c>
        /// </summary>
        [TestMethod]
        [TestCategory("Integration")]
        public async Task BuildAsync_OfficialDataUrl_DownloadsCurrentList()
        {
            var cachePath = Path.Combine(Path.GetTempPath(), $"nager-publicsuffix-{Guid.NewGuid():N}");
            Directory.CreateDirectory(cachePath);

            try
            {
                var logger = LoggerHelper.GetLogger<CachedHttpRuleProvider>();
                using var httpClient = new HttpClient();
                var cacheProvider = new LocalFileSystemCacheProvider(cachePath: cachePath);

                var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient, logger: logger.Object);
                var buildSuccessful = await ruleProvider.BuildAsync();

                Assert.IsTrue(buildSuccessful);
                Assert.IsTrue(cacheProvider.IsCacheValid());

                var domainParser = new DomainParser(ruleProvider);
                Assert.AreEqual("example.co.uk", domainParser.Parse("www.example.co.uk")?.RegistrableDomain);
            }
            finally
            {
                Directory.Delete(cachePath, recursive: true);
            }
        }
    }
}
