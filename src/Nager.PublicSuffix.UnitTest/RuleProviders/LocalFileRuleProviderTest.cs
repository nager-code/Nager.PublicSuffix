using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nager.PublicSuffix.Exceptions;
using Nager.PublicSuffix.Models;
using Nager.PublicSuffix.RuleParsers;
using Nager.PublicSuffix.RuleProviders;
using Nager.PublicSuffix.UnitTest.Helpers;
using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Nager.PublicSuffix.UnitTest.RuleProviders
{
    [TestClass]
    public class LocalFileRuleProviderTest
    {
        [TestMethod]
        public async Task BuildAsync_BundledSnapshot_LoadsAllTopLevelDomains()
        {
            var ruleProvider = new LocalFileRuleProvider(PublicSuffixListSnapshot.FilePath);

            await ruleProvider.BuildAsync();

            var domainDataStructure = ruleProvider.GetDomainDataStructure();

            Assert.IsNotNull(domainDataStructure);
            //Number of top level domains of the bundled snapshot, update it together with public_suffix_list.dat
            Assert.HasCount(1446, domainDataStructure.Nested);
        }

        [TestMethod]
        public void Constructor_WithoutFilePath_ThrowsArgumentNullException()
        {
            var exception = Assert.ThrowsExactly<ArgumentNullException>(() => new LocalFileRuleProvider(null));

            Assert.AreEqual("filePath", exception.ParamName);
        }

        [TestMethod]
        [DataRow("")]
        [DataRow(" ")]
        public void Constructor_EmptyFilePath_ThrowsArgumentException(string filePath)
        {
            var exception = Assert.ThrowsExactly<ArgumentException>(() => new LocalFileRuleProvider(filePath));

            Assert.AreEqual("filePath", exception.ParamName);
        }

        [TestMethod]
        public void GetDomainDataStructure_BeforeBuild_ReturnsNull()
        {
            var ruleProvider = new LocalFileRuleProvider(PublicSuffixListSnapshot.FilePath);

            Assert.IsNull(ruleProvider.GetDomainDataStructure());
        }

        [TestMethod]
        public async Task BuildAsync_FileDoesNotExist_ThrowsRuleLoadException()
        {
            var ruleProvider = new LocalFileRuleProvider("file_does_not_exist.dat");

            var exception = await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync());

            Assert.IsInstanceOfType<FileNotFoundException>(exception.InnerException);
            Assert.Contains("file_does_not_exist.dat", exception.Message);
            Assert.IsNull(ruleProvider.GetDomainDataStructure());
        }

        [TestMethod]
        public async Task BuildAsync_DirectoryDoesNotExist_ThrowsRuleLoadException()
        {
            var ruleProvider = new LocalFileRuleProvider(Path.Combine("directory_does_not_exist", "rules.dat"));

            var exception = await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync());

            Assert.IsInstanceOfType<DirectoryNotFoundException>(exception.InnerException);
        }

        [TestMethod]
        [DataRow("com\nfoo..bar\n")]
        [DataRow("<!DOCTYPE html>\n<html><body>Not Found</body></html>")]
        public async Task BuildAsync_FileWithInvalidRule_ThrowsRuleLoadException(string content)
        {
            var filePath = Path.Combine(Path.GetTempPath(), $"nager-publicsuffix-{Guid.NewGuid():N}.dat");
            File.WriteAllText(filePath, content);

            try
            {
                var ruleProvider = new LocalFileRuleProvider(filePath);

                var exception = await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync());

                Assert.IsInstanceOfType<FormatException>(exception.InnerException);
                Assert.IsNull(ruleProvider.GetDomainDataStructure());
            }
            finally
            {
                File.Delete(filePath);
            }
        }

        //The message names the cause, a comment line that is too long is not an invalid rule
        [TestMethod]
        [DataRow("com\nfoo..bar\n", "Rule contains empty part")]
        [DataRow("long comment", "Line is longer than 16384 characters")]
        public async Task BuildAsync_InvalidData_MessageNamesCause(string content, string expectedCause)
        {
            if (content == "long comment")
            {
                content = $"com\n// {new string('a', TldRuleParser.MaximumLineLength)}\nuk\n";
            }

            var filePath = Path.Combine(Path.GetTempPath(), $"nager-publicsuffix-{Guid.NewGuid():N}.dat");
            File.WriteAllText(filePath, content);

            try
            {
                var ruleProvider = new LocalFileRuleProvider(filePath);

                var exception = await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync());

                Assert.IsInstanceOfType<FormatException>(exception.InnerException);
                Assert.AreEqual($"The data is not a valid public suffix list. {expectedCause}", exception.Message);
            }
            finally
            {
                File.Delete(filePath);
            }
        }

        [TestMethod]
        public async Task BuildAsync_Canceled_ThrowsOperationCanceledException()
        {
            using var cancellationTokenSource = new CancellationTokenSource();
            cancellationTokenSource.Cancel();

            var ruleProvider = new LocalFileRuleProvider(PublicSuffixListSnapshot.FilePath);

            await Assert.ThrowsAsync<OperationCanceledException>(() => ruleProvider.BuildAsync(cancellationToken: cancellationTokenSource.Token));
            Assert.IsNull(ruleProvider.GetDomainDataStructure());
        }

        /// <summary>
        /// A file without a rule is not valid like an empty download, otherwise every domain is invalid without a message
        /// </summary>
        [TestMethod]
        [DataRow("")]
        [DataRow("\n\n   \n")]
        [DataRow("// a file without a rule\n")]
        [DataRow("// ===BEGIN ICANN DOMAINS===\n// ===END ICANN DOMAINS===\n")]
        public async Task BuildAsync_FileWithoutRule_ThrowsRuleLoadException(string content)
        {
            var filePath = CreateRuleFile(content);

            try
            {
                var ruleProvider = new LocalFileRuleProvider(filePath);

                var exception = await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync());

                Assert.Contains(filePath, exception.Message);
                Assert.Contains("does not contain a rule", exception.Message);
                Assert.IsNull(ruleProvider.GetDomainDataStructure());
            }
            finally
            {
                File.Delete(filePath);
            }
        }

        /// <summary>
        /// The http rule providers report data without a rule of the division in the same way
        /// </summary>
        [TestMethod]
        [DataRow(TldRuleDivisionFilter.ICANNOnly, "// ===BEGIN PRIVATE DOMAINS===\nblogspot.com\n// ===END PRIVATE DOMAINS===\n")]
        [DataRow(TldRuleDivisionFilter.PrivateOnly, "// ===BEGIN ICANN DOMAINS===\ncom\nco.uk\n// ===END ICANN DOMAINS===\n")]
        public async Task BuildAsync_DivisionFilterRemovesAllRules_ThrowsRuleLoadException(
            TldRuleDivisionFilter tldRuleDivisionFilter,
            string content)
        {
            var filePath = CreateRuleFile(content);

            try
            {
                var ruleProvider = new LocalFileRuleProvider(filePath, tldRuleDivisionFilter);

                var exception = await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync());

                Assert.Contains("does not contain a rule", exception.Message);
                Assert.IsNull(ruleProvider.GetDomainDataStructure());

                using var httpClient = new HttpClient(StubHttpMessageHandler.WithContent(content));
                using var httpRuleProvider = new SimpleHttpRuleProvider(httpClient: httpClient, tldRuleDivisionFilter: tldRuleDivisionFilter);

                await Assert.ThrowsExactlyAsync<RuleLoadException>(() => httpRuleProvider.BuildAsync());
            }
            finally
            {
                File.Delete(filePath);
            }
        }

        [TestMethod]
        [DataRow("")]
        [DataRow("// a file without a rule\n")]
        [DataRow("com\nfoo..bar\n")]
        public async Task BuildAsync_UnusableFileAfterSuccessfulBuild_KeepsExistingRules(string content)
        {
            var filePath = CreateRuleFile("com\nco.uk\n");

            try
            {
                var ruleProvider = new LocalFileRuleProvider(filePath);
                await ruleProvider.BuildAsync();
                var domainDataStructure = ruleProvider.GetDomainDataStructure();

                File.WriteAllText(filePath, content);

                await Assert.ThrowsExactlyAsync<RuleLoadException>(() => ruleProvider.BuildAsync());
                Assert.AreSame(domainDataStructure, ruleProvider.GetDomainDataStructure());

                var domainParser = new DomainParser(ruleProvider);
                Assert.IsTrue(domainParser.IsValidDomain("www.example.co.uk"));
            }
            finally
            {
                File.Delete(filePath);
            }
        }

        private static string CreateRuleFile(string content)
        {
            var filePath = Path.Combine(Path.GetTempPath(), $"nager-publicsuffix-{Guid.NewGuid():N}.dat");
            File.WriteAllText(filePath, content);

            return filePath;
        }

        //no-ip.co.uk is a private rule, co.uk is an ICANN rule
        [TestMethod]
        [DataRow(TldRuleDivisionFilter.All, "web.no-ip.co.uk", "web.no-ip.co.uk")]
        [DataRow(TldRuleDivisionFilter.All, "web.co.uk", "web.co.uk")]
        [DataRow(TldRuleDivisionFilter.ICANNOnly, "web.no-ip.co.uk", "no-ip.co.uk")]
        [DataRow(TldRuleDivisionFilter.ICANNOnly, "web.co.uk", "web.co.uk")]
        [DataRow(TldRuleDivisionFilter.PrivateOnly, "web.no-ip.co.uk", "web.no-ip.co.uk")]
        //Without the ICANN rules uk is not listed, the implicit rule * prevails
        [DataRow(TldRuleDivisionFilter.PrivateOnly, "web.co.uk", "co.uk")]
        public async Task BuildAsync_DivisionFilter_LoadsOnlyRulesOfDivision(
            TldRuleDivisionFilter tldRuleDivisionFilter,
            string domain,
            string expectedRegistrableDomain)
        {
            var ruleProvider = new LocalFileRuleProvider(PublicSuffixListSnapshot.FilePath, tldRuleDivisionFilter);
            await ruleProvider.BuildAsync();

            var domainParser = new DomainParser(ruleProvider);
            var domainInfo = domainParser.Parse(domain);

            Assert.AreEqual(expectedRegistrableDomain, domainInfo?.RegistrableDomain);
        }

        //A typing error must not load other rules than intended
        [TestMethod]
        [DataRow("Unknown")]
        [DataRow("ICANOnly")]
        [DataRow("ICANN")]
        [DataRow("99")]
        [DataRow("-1")]
        [DataRow("ICANNOnly,PrivateOnly")]
        public void Constructor_InvalidDivisionFilterInConfiguration_ThrowsInvalidOperationException(string configurationValue)
        {
            var configuration = ConfigurationHelper.Create("TldRuleDivisionFilter", configurationValue);
            using var httpClient = new HttpClient(StubHttpMessageHandler.WithContent("com"));
            var cacheProvider = new InMemoryStreamingCacheProvider(ReadMode.ReadToEnd);

            var exception = Assert.ThrowsExactly<InvalidOperationException>(() => new LocalFileRuleProvider(PublicSuffixListSnapshot.FilePath, TldRuleDivisionFilter.ICANNOnly, configuration));

            //The message names the value, the key and the valid values
            Assert.Contains($"'{configurationValue}'", exception.Message);
            Assert.Contains("Nager:PublicSuffix:TldRuleDivisionFilter", exception.Message);
            Assert.Contains("ICANNOnly, PrivateOnly, All", exception.Message);

            //All providers read the filter in the same way
            Assert.ThrowsExactly<InvalidOperationException>(() => new SimpleHttpRuleProvider(configuration, httpClient));
            Assert.ThrowsExactly<InvalidOperationException>(() => new CachedHttpRuleProvider(cacheProvider, httpClient, configuration));
        }

        [TestMethod]
        [DataRow("ICANNOnly", "no-ip.co.uk")]
        [DataRow("PrivateOnly", "web.no-ip.co.uk")]
        [DataRow("All", "web.no-ip.co.uk")]
        //The case of the value is ignored
        [DataRow("icannonly", "no-ip.co.uk")]
        [DataRow("ICANNONLY", "no-ip.co.uk")]
        [DataRow("IcannOnly", "no-ip.co.uk")]
        [DataRow(" ICANNOnly ", "no-ip.co.uk")]
        [DataRow("privateonly", "web.no-ip.co.uk")]
        [DataRow("all", "web.no-ip.co.uk")]
        //The number of a filter
        [DataRow("0", "no-ip.co.uk")]
        //Without a value the parameter is used
        [DataRow("", "web.no-ip.co.uk")]
        [DataRow(" ", "web.no-ip.co.uk")]
        public async Task BuildAsync_DivisionFilterFromConfiguration_OverridesParameter(
            string configurationValue,
            string expectedRegistrableDomain)
        {
            var configuration = ConfigurationHelper.Create("TldRuleDivisionFilter", configurationValue);

            var ruleProvider = new LocalFileRuleProvider(PublicSuffixListSnapshot.FilePath, TldRuleDivisionFilter.All, configuration);
            await ruleProvider.BuildAsync();

            var domainParser = new DomainParser(ruleProvider);
            var domainInfo = domainParser.Parse("web.no-ip.co.uk");

            Assert.IsNotNull(domainInfo);
            Assert.AreEqual(expectedRegistrableDomain, domainInfo.RegistrableDomain);
        }
    }
}
