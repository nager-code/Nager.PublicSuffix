using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nager.PublicSuffix.Models;
using Nager.PublicSuffix.RuleProviders;
using Nager.PublicSuffix.UnitTest.Helpers;
using System;
using System.IO;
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

            var buildSuccessful = await ruleProvider.BuildAsync();
            Assert.IsTrue(buildSuccessful);

            var domainDataStructure = ruleProvider.GetDomainDataStructure();

            Assert.IsNotNull(domainDataStructure);
            Assert.HasCount(1460, domainDataStructure.Nested);
        }

        [TestMethod]
        public void GetDomainDataStructure_BeforeBuild_ReturnsNull()
        {
            var ruleProvider = new LocalFileRuleProvider(PublicSuffixListSnapshot.FilePath);

            Assert.IsNull(ruleProvider.GetDomainDataStructure());
        }

        [TestMethod]
        public async Task BuildAsync_FileDoesNotExist_ThrowsFileNotFoundException()
        {
            var ruleProvider = new LocalFileRuleProvider("file_does_not_exist.dat");

            await Assert.ThrowsExactlyAsync<FileNotFoundException>(() => ruleProvider.BuildAsync());
        }

        [TestMethod]
        public async Task BuildAsync_FileWithoutRule_BuildsEmptyDomainDataStructure()
        {
            var filePath = Path.Combine(Path.GetTempPath(), $"nager-publicsuffix-{Guid.NewGuid():N}.dat");
            File.WriteAllText(filePath, "// a file without a rule\n");

            try
            {
                var ruleProvider = new LocalFileRuleProvider(filePath);

                var buildSuccessful = await ruleProvider.BuildAsync();
                Assert.IsTrue(buildSuccessful);

                var domainDataStructure = ruleProvider.GetDomainDataStructure();

                Assert.IsNotNull(domainDataStructure);
                Assert.IsEmpty(domainDataStructure.Nested);
            }
            finally
            {
                File.Delete(filePath);
            }
        }

        //blogspot.co.ke is a private rule, co.ke is an ICANN rule
        [TestMethod]
        [DataRow(TldRuleDivisionFilter.All, "web.blogspot.co.ke", "web.blogspot.co.ke")]
        [DataRow(TldRuleDivisionFilter.All, "web.co.ke", "web.co.ke")]
        [DataRow(TldRuleDivisionFilter.ICANNOnly, "web.blogspot.co.ke", "blogspot.co.ke")]
        [DataRow(TldRuleDivisionFilter.ICANNOnly, "web.co.ke", "web.co.ke")]
        [DataRow(TldRuleDivisionFilter.PrivateOnly, "web.blogspot.co.ke", "web.blogspot.co.ke")]
        //Without the ICANN rules ke is not listed, the implicit rule * prevails
        [DataRow(TldRuleDivisionFilter.PrivateOnly, "web.co.ke", "co.ke")]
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

        [TestMethod]
        [DataRow("ICANNOnly", "blogspot.co.ke")]
        [DataRow("PrivateOnly", "web.blogspot.co.ke")]
        [DataRow("All", "web.blogspot.co.ke")]
        //An unknown value falls back to all rules
        [DataRow("Unknown", "web.blogspot.co.ke")]
        public async Task BuildAsync_DivisionFilterFromConfiguration_OverridesParameter(
            string configurationValue,
            string expectedRegistrableDomain)
        {
            var configuration = ConfigurationHelper.Create("TldRuleDivisionFilter", configurationValue);

            var ruleProvider = new LocalFileRuleProvider(PublicSuffixListSnapshot.FilePath, TldRuleDivisionFilter.All, configuration);
            await ruleProvider.BuildAsync();

            var domainParser = new DomainParser(ruleProvider);
            var domainInfo = domainParser.Parse("web.blogspot.co.ke");

            Assert.IsNotNull(domainInfo);
            Assert.AreEqual(expectedRegistrableDomain, domainInfo.RegistrableDomain);
        }
    }
}
