using Microsoft.Extensions.Configuration;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nager.PublicSuffix.Models;
using Nager.PublicSuffix.RuleProviders;
using Nager.PublicSuffix.RuleProviders.CacheProviders;
using Nager.PublicSuffix.UnitTest.Helpers;
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;

namespace Nager.PublicSuffix.UnitTest
{
    [TestClass]
    public class RuleProviderTest
    {
        private const string RuleData =
            "// ===BEGIN ICANN DOMAINS===\ncom\nuk\nco.uk\n// ===END ICANN DOMAINS===\n" +
            "// ===BEGIN PRIVATE DOMAINS===\nblogspot.com\n// ===END PRIVATE DOMAINS===\n";

        private string _cacheDirectory;

        public TestContext TestContext { get; set; }

        [TestInitialize]
        public void TestInitialize()
        {
            this._cacheDirectory = Path.Combine(Path.GetTempPath(), $"publicsuffix-unittest-{Guid.NewGuid():N}");
            Directory.CreateDirectory(this._cacheDirectory);
        }

        [TestCleanup]
        public void TestCleanup()
        {
            Directory.Delete(this._cacheDirectory, recursive: true);
        }

        [TestMethod]
        public async Task WebTldRuleProviderTest()
        {
            var loggerMock = LoggerHelper.GetLogger<CachedHttpRuleProvider>();

            var builder = new ConfigurationBuilder();
            using var httpClient = new HttpClient();

            var configuration = builder.Build();

            var cacheProvider = new LocalFileSystemCacheProvider();
            var webRuleProvider = new CachedHttpRuleProvider(loggerMock.Object, configuration, cacheProvider, httpClient);
            var domainDataStructure = await webRuleProvider.BuildAsync();
            Assert.IsTrue(domainDataStructure);
        }

        [TestMethod]
        public async Task FileTldRuleProviderTest()
        {
            var localFileRuleProvider = new LocalFileRuleProvider("public_suffix_list.dat");

            var buildSuccessful = await localFileRuleProvider.BuildAsync();
            Assert.IsTrue(buildSuccessful);

            var domainDataStructure = localFileRuleProvider.GetDomainDataStructure();

            Assert.HasCount(1460, domainDataStructure.Nested);
        }

        [TestMethod]
        public async Task FileTldRuleProviderWithDivisionFilterTest()
        {
            var filePath = Path.Combine(this._cacheDirectory, "rules.dat");
            await File.WriteAllTextAsync(filePath, RuleData, TestContext.CancellationToken);

            var localFileRuleProvider = new LocalFileRuleProvider(filePath, TldRuleDivisionFilter.ICANNOnly);

            var buildSuccessful = await localFileRuleProvider.BuildAsync(cancellationToken: TestContext.CancellationToken);
            Assert.IsTrue(buildSuccessful);

            var domainDataStructure = localFileRuleProvider.GetDomainDataStructure();
            Assert.HasCount(2, domainDataStructure.Nested);
            Assert.IsEmpty(domainDataStructure.Nested["com"].Nested);
            Assert.HasCount(1, domainDataStructure.Nested["uk"].Nested);
        }

        [TestMethod]
        public async Task SimpleHttpRuleProvider_ValidResponse_BuildSuccessful()
        {
            var httpMessageHandler = new StaticHttpMessageHandler(RuleData);
            using var httpClient = new HttpClient(httpMessageHandler);
            using var ruleProvider = new SimpleHttpRuleProvider(httpClient: httpClient);

            var buildSuccessful = await ruleProvider.BuildAsync(cancellationToken: TestContext.CancellationToken);
            Assert.IsTrue(buildSuccessful);

            var domainParser = new DomainParser(ruleProvider);
            Assert.AreEqual("example.co.uk", domainParser.Parse("www.example.co.uk").RegistrableDomain);
            Assert.AreEqual("example.blogspot.com", domainParser.Parse("www.example.blogspot.com").RegistrableDomain);
        }

        [TestMethod]
        public async Task SimpleHttpRuleProvider_ErrorStatusCode_BuildFailed()
        {
            var httpMessageHandler = new StaticHttpMessageHandler(RuleData, HttpStatusCode.InternalServerError);
            using var httpClient = new HttpClient(httpMessageHandler);
            using var ruleProvider = new SimpleHttpRuleProvider(httpClient: httpClient);

            var buildSuccessful = await ruleProvider.BuildAsync(cancellationToken: TestContext.CancellationToken);
            Assert.IsFalse(buildSuccessful);
            Assert.IsNull(ruleProvider.GetDomainDataStructure());
        }

        [TestMethod]
        [DataRow("")]
        [DataRow("// a response without a rule\n")]
        public async Task SimpleHttpRuleProvider_ResponseWithoutRule_BuildFailed(string content)
        {
            var httpMessageHandler = new StaticHttpMessageHandler(RuleData);
            using var httpClient = new HttpClient(httpMessageHandler);
            using var ruleProvider = new SimpleHttpRuleProvider(httpClient: httpClient);

            Assert.IsTrue(await ruleProvider.BuildAsync(cancellationToken: TestContext.CancellationToken));
            var domainDataStructure = ruleProvider.GetDomainDataStructure();

            httpMessageHandler.Content = content;

            Assert.IsFalse(await ruleProvider.BuildAsync(cancellationToken: TestContext.CancellationToken));
            Assert.AreSame(domainDataStructure, ruleProvider.GetDomainDataStructure());
        }

        [TestMethod]
        public async Task SimpleHttpRuleProvider_InvalidRule_ThrowsFormatException()
        {
            var httpMessageHandler = new StaticHttpMessageHandler("com\nfoo..bar\n");
            using var httpClient = new HttpClient(httpMessageHandler);
            using var ruleProvider = new SimpleHttpRuleProvider(httpClient: httpClient);

            await Assert.ThrowsExactlyAsync<FormatException>(() => ruleProvider.BuildAsync(cancellationToken: TestContext.CancellationToken));
            Assert.IsNull(ruleProvider.GetDomainDataStructure());
        }

        [TestMethod]
        public async Task FileTldRuleProvider_FileWithoutRule_BuildSuccessful()
        {
            var filePath = Path.Combine(this._cacheDirectory, "rules.dat");
            await File.WriteAllTextAsync(filePath, string.Empty, TestContext.CancellationToken);

            var localFileRuleProvider = new LocalFileRuleProvider(filePath);

            Assert.IsTrue(await localFileRuleProvider.BuildAsync(cancellationToken: TestContext.CancellationToken));
            Assert.IsEmpty(localFileRuleProvider.GetDomainDataStructure().Nested);
        }

        [TestMethod]
        public async Task CachedHttpRuleProvider_StreamingCache_DownloadOnlyOnce()
        {
            var httpMessageHandler = new StaticHttpMessageHandler(RuleData);
            using var httpClient = new HttpClient(httpMessageHandler);
            var cacheProvider = new LocalFileSystemCacheProvider(cachePath: this._cacheDirectory);

            var ruleProvider1 = new CachedHttpRuleProvider(cacheProvider, httpClient);
            Assert.IsTrue(await ruleProvider1.BuildAsync(cancellationToken: TestContext.CancellationToken));
            Assert.AreEqual(1, httpMessageHandler.RequestCount);
            Assert.IsTrue(cacheProvider.IsCacheValid());

            var ruleProvider2 = new CachedHttpRuleProvider(cacheProvider, httpClient, tldRuleDivisionFilter: TldRuleDivisionFilter.ICANNOnly);
            Assert.IsTrue(await ruleProvider2.BuildAsync(cancellationToken: TestContext.CancellationToken));
            Assert.AreEqual(1, httpMessageHandler.RequestCount);

            Assert.IsTrue(await ruleProvider2.BuildAsync(ignoreCache: true, TestContext.CancellationToken));
            Assert.AreEqual(2, httpMessageHandler.RequestCount);

            Assert.AreEqual("example.blogspot.com", new DomainParser(ruleProvider1).Parse("www.example.blogspot.com").RegistrableDomain);
            Assert.AreEqual("blogspot.com", new DomainParser(ruleProvider2).Parse("www.example.blogspot.com").RegistrableDomain);

            //Only the cache file is in the directory, no temporary files
            Assert.HasCount(1, Directory.GetFiles(this._cacheDirectory));
        }

        [TestMethod]
        public async Task CachedHttpRuleProvider_ExpiredCache_BuildSuccessful()
        {
            var httpMessageHandler = new StaticHttpMessageHandler(RuleData);
            using var httpClient = new HttpClient(httpMessageHandler);
            var cacheProvider = new LocalFileSystemCacheProvider(cachePath: this._cacheDirectory, cacheTimeToLive: TimeSpan.Zero);
            var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);

            Assert.IsTrue(await ruleProvider.BuildAsync(cancellationToken: TestContext.CancellationToken));
            Assert.IsTrue(await ruleProvider.BuildAsync(cancellationToken: TestContext.CancellationToken));
            Assert.AreEqual(2, httpMessageHandler.RequestCount);
            Assert.HasCount(2, ruleProvider.GetDomainDataStructure().Nested);
        }

        [TestMethod]
        public async Task CachedHttpRuleProvider_FailedDownload_CacheIsNotChanged()
        {
            var httpMessageHandler = new StaticHttpMessageHandler(RuleData);
            using var httpClient = new HttpClient(httpMessageHandler);
            var cacheProvider = new LocalFileSystemCacheProvider(cachePath: this._cacheDirectory);
            var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);

            Assert.IsTrue(await ruleProvider.BuildAsync(cancellationToken: TestContext.CancellationToken));

            httpMessageHandler.StatusCode = HttpStatusCode.ServiceUnavailable;
            httpMessageHandler.Content = "Service Unavailable";

            Assert.IsFalse(await ruleProvider.BuildAsync(ignoreCache: true, TestContext.CancellationToken));
            Assert.AreEqual(RuleData, await cacheProvider.GetAsync());
            Assert.HasCount(2, ruleProvider.GetDomainDataStructure().Nested);
        }

        [TestMethod]
        public async Task CachedHttpRuleProvider_NonStreamingCache_BuildSuccessful()
        {
            var httpMessageHandler = new StaticHttpMessageHandler(RuleData);
            using var httpClient = new HttpClient(httpMessageHandler);
            var cacheProvider = new InMemoryCacheProvider();
            var ruleProvider = new CachedHttpRuleProvider(cacheProvider, httpClient);

            Assert.IsTrue(await ruleProvider.BuildAsync(cancellationToken: TestContext.CancellationToken));
            Assert.IsTrue(await ruleProvider.BuildAsync(cancellationToken: TestContext.CancellationToken));
            Assert.AreEqual(1, httpMessageHandler.RequestCount);
            Assert.AreEqual(RuleData, await cacheProvider.GetAsync());
            Assert.AreEqual("example.co.uk", new DomainParser(ruleProvider).Parse("www.example.co.uk").RegistrableDomain);
        }

        [TestMethod]
        public async Task LocalFileSystemCacheProvider_SetReader_DataIsReadable()
        {
            var cacheProvider = new LocalFileSystemCacheProvider(cachePath: this._cacheDirectory);
            Assert.IsFalse(cacheProvider.IsCacheValid());
            Assert.IsNull(await cacheProvider.GetReaderAsync());

            //Larger than the internal buffer
            var data = string.Join("\n", Enumerable.Range(0, 5000).Select(i => $"rule{i}.ελ"));

            using (var source = new ChunkedStringReader(data, 1000))
            {
                await cacheProvider.SetAsync(source, TestContext.CancellationToken);
            }

            Assert.IsTrue(cacheProvider.IsCacheValid());
            Assert.AreEqual(data, await cacheProvider.GetAsync());

            using var reader = await cacheProvider.GetReaderAsync();
            Assert.AreEqual(data, await reader.ReadToEndAsync(TestContext.CancellationToken));
        }

        [TestMethod]
        public async Task LocalFileSystemCacheProvider_FailingReader_ExistingCacheIsKept()
        {
            var cacheProvider = new LocalFileSystemCacheProvider(cachePath: this._cacheDirectory);
            await cacheProvider.SetAsync(RuleData);

            var data = new string('x', 20000);
            using var source = new ChunkedStringReader(data, 1000, failAtPosition: 10000);
            await Assert.ThrowsExactlyAsync<IOException>(() => cacheProvider.SetAsync(source, TestContext.CancellationToken));

            Assert.AreEqual(RuleData, await cacheProvider.GetAsync());
            Assert.HasCount(1, Directory.GetFiles(this._cacheDirectory));
        }

        private class InMemoryCacheProvider : ICacheProvider
        {
            private string _data;

            public Task<string> GetAsync() => Task.FromResult(this._data);

            public Task SetAsync(string data)
            {
                this._data = data;
                return Task.CompletedTask;
            }

            public bool IsCacheValid() => this._data != null;
        }
    }
}
