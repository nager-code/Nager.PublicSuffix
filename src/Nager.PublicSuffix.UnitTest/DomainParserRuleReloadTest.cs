using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nager.PublicSuffix.Extensions;
using Nager.PublicSuffix.Models;
using Nager.PublicSuffix.RuleProviders;
using System.Threading;
using System.Threading.Tasks;

namespace Nager.PublicSuffix.UnitTest
{
    /// <summary>
    /// Tests of the <see cref="DomainParser"/> with a rule provider that loads new rules between two calls
    /// </summary>
    [TestClass]
    public class DomainParserRuleReloadTest
    {
        /// <summary>
        /// A rule provider that returns a new tree with the same rules for every call, like a rule provider that reloads its rules
        /// </summary>
        private sealed class ReloadingRuleProvider : IRuleProvider
        {
            public int CallCount { get; private set; }

            public Task BuildAsync(bool ignoreCache = false, CancellationToken cancellationToken = default)
            {
                return Task.CompletedTask;
            }

            public DomainDataStructure GetDomainDataStructure()
            {
                this.CallCount++;

                var domainDataStructure = new DomainDataStructure("*", new TldRule("*"));
                domainDataStructure.AddRules(new[] { new TldRule("com"), new TldRule("co.uk") });

                return domainDataStructure;
            }
        }

        //The top level domain is not part of the list, only the implicit rule "*" matches
        [DataRow("sub.test.unlisted")]
        [DataRow("test.unlisted")]
        [TestMethod]
        public void TryParse_UnlistedTopLevelDomainAndRulesReloaded_ReturnsFalse(string domain)
        {
            var domainParser = new DomainParser(new ReloadingRuleProvider());

            Assert.IsFalse(domainParser.TryParse(domain, out var domainInfo));
            Assert.IsNull(domainInfo);
            Assert.IsFalse(domainParser.IsValidDomain(domain));

            //Parse returns the domain info of the implicit rule "*"
            Assert.IsNotNull(domainParser.Parse(domain));
        }

        [DataRow("sub.test.com", "test.com")]
        [DataRow("www.example.co.uk", "example.co.uk")]
        [TestMethod]
        public void TryParse_ListedTopLevelDomainAndRulesReloaded_ReturnsTrue(string domain, string expectedRegistrableDomain)
        {
            var domainParser = new DomainParser(new ReloadingRuleProvider());

            Assert.IsTrue(domainParser.TryParse(domain, out var domainInfo));
            Assert.AreEqual(expectedRegistrableDomain, domainInfo.RegistrableDomain);
            Assert.IsTrue(domainParser.IsValidDomain(domain));
        }

        [TestMethod]
        public void TryParse_Domain_GetsRulesOnce()
        {
            var ruleProvider = new ReloadingRuleProvider();
            var domainParser = new DomainParser(ruleProvider);

            domainParser.TryParse("test.unlisted", out _);

            Assert.AreEqual(1, ruleProvider.CallCount);
        }
    }
}
