using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nager.PublicSuffix.Models;
using Nager.PublicSuffix.RuleProviders;
using Nager.PublicSuffix.UnitTest.Helpers;
using System.Net;
using System.Net.Http;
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

        [TestMethod]
        public async Task BuildAsync_DownloadsRulesFromDefaultDataUrl()
        {
            var httpMessageHandler = StubHttpMessageHandler.WithContent(RuleData);
            using var httpClient = new HttpClient(httpMessageHandler);

            using var ruleProvider = new SimpleHttpRuleProvider(httpClient: httpClient);
            var buildSuccessful = await ruleProvider.BuildAsync();

            Assert.IsTrue(buildSuccessful);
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
            var buildSuccessful = await ruleProvider.BuildAsync();

            Assert.IsTrue(buildSuccessful);
            CollectionAssert.AreEqual(new[] { "https://example.com/custom_list.dat" }, httpMessageHandler.RequestUrls);
        }

        [TestMethod]
        public async Task BuildAsync_DivisionFilter_LoadsOnlyRulesOfDivision()
        {
            using var httpClient = new HttpClient(StubHttpMessageHandler.WithContent(RuleData));

            using var ruleProvider = new SimpleHttpRuleProvider(httpClient: httpClient, tldRuleDivisionFilter: TldRuleDivisionFilter.ICANNOnly);
            var buildSuccessful = await ruleProvider.BuildAsync();

            Assert.IsTrue(buildSuccessful);

            var domainParser = new DomainParser(ruleProvider);
            Assert.AreEqual("blogspot.com", domainParser.Parse("www.test.blogspot.com")?.RegistrableDomain);
        }

        [TestMethod]
        [DataRow(HttpStatusCode.NotFound)]
        [DataRow(HttpStatusCode.InternalServerError)]
        public async Task BuildAsync_DownloadFailsWithStatusCode_ReturnsFalse(HttpStatusCode statusCode)
        {
            using var httpClient = new HttpClient(StubHttpMessageHandler.WithStatusCode(statusCode));

            using var ruleProvider = new SimpleHttpRuleProvider(httpClient: httpClient);
            var buildSuccessful = await ruleProvider.BuildAsync();

            Assert.IsFalse(buildSuccessful);
            Assert.IsNull(ruleProvider.GetDomainDataStructure());
        }

        [TestMethod]
        public async Task BuildAsync_DownloadFailsWithException_ReturnsFalse()
        {
            using var httpClient = new HttpClient(StubHttpMessageHandler.WithException(new HttpRequestException("No network")));

            using var ruleProvider = new SimpleHttpRuleProvider(httpClient: httpClient);
            var buildSuccessful = await ruleProvider.BuildAsync();

            Assert.IsFalse(buildSuccessful);
            Assert.IsNull(ruleProvider.GetDomainDataStructure());
        }

        [TestMethod]
        public async Task BuildAsync_EmptyResponse_ReturnsFalse()
        {
            using var httpClient = new HttpClient(StubHttpMessageHandler.WithContent(string.Empty));

            using var ruleProvider = new SimpleHttpRuleProvider(httpClient: httpClient);
            var buildSuccessful = await ruleProvider.BuildAsync();

            Assert.IsFalse(buildSuccessful);
            Assert.IsNull(ruleProvider.GetDomainDataStructure());
        }
    }
}
