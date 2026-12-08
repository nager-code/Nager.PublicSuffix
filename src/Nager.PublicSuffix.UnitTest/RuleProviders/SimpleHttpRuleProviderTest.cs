using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nager.PublicSuffix.Exceptions;
using Nager.PublicSuffix.Models;
using Nager.PublicSuffix.RuleProviders;
using Nager.PublicSuffix.UnitTest.Helpers;
using System;
using System.Net;
using System.Net.Http;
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
    }
}
