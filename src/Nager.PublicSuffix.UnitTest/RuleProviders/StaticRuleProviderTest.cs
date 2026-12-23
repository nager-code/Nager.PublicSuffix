using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nager.PublicSuffix.Extensions;
using Nager.PublicSuffix.Models;
using Nager.PublicSuffix.RuleProviders;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Nager.PublicSuffix.UnitTest.RuleProviders
{
    [TestClass]
    public class StaticRuleProviderTest
    {
        public TestContext TestContext { get; set; }

        [TestMethod]
        public async Task Constructor_WithRules_ProvidesDomainDataStructure()
        {
            var ruleProvider = new StaticRuleProvider(new List<TldRule> { new TldRule("com"), new TldRule("co.uk") });

            await ruleProvider.BuildAsync(cancellationToken: this.TestContext.CancellationToken);

            var domainDataStructure = ruleProvider.GetDomainDataStructure();
            Assert.IsNotNull(domainDataStructure);
            Assert.IsTrue(domainDataStructure.Nested.ContainsKey("com"));
            Assert.IsTrue(domainDataStructure.Nested.ContainsKey("uk"));
        }

        [TestMethod]
        public void Constructor_WithDomainDataStructure_ProvidesSameInstance()
        {
            var domainDataStructure = new DomainDataStructure("*", new TldRule("*"));

            var ruleProvider = new StaticRuleProvider(domainDataStructure);

            Assert.AreSame(domainDataStructure, ruleProvider.GetDomainDataStructure());
        }

        [TestMethod]
        public void Constructor_WithoutDomainDataStructure_ThrowsArgumentNullException()
        {
            var exception = Assert.ThrowsExactly<ArgumentNullException>(() => new StaticRuleProvider((DomainDataStructure)null));

            Assert.AreEqual("domainDataStructure", exception.ParamName);
        }

        [TestMethod]
        public void Constructor_WithoutRules_ThrowsArgumentNullException()
        {
            var exception = Assert.ThrowsExactly<ArgumentNullException>(() => new StaticRuleProvider((IEnumerable<TldRule>)null));

            Assert.AreEqual("rules", exception.ParamName);
        }

        [TestMethod]
        public void Constructor_WithEmptyRules_OnlyImplicitRuleMatches()
        {
            var ruleProvider = new StaticRuleProvider(new List<TldRule>());
            var domainParser = new DomainParser(ruleProvider);

            var domainInfo = domainParser.Parse("www.example.com");

            Assert.IsNotNull(domainInfo);
            Assert.AreEqual("example.com", domainInfo.RegistrableDomain);
            Assert.IsFalse(domainParser.IsValidDomain("www.example.com"));
        }

        /// <summary>
        /// Without the rule * at the root no domain can be parsed, the failure must not appear only on the first Parse
        /// </summary>
        [TestMethod]
        public void Constructor_RootWithoutRule_ThrowsArgumentException()
        {
            var domainDataStructure = new DomainDataStructure("*");
            domainDataStructure.AddRule(new TldRule("com"));

            var exception = Assert.ThrowsExactly<ArgumentException>(() => new StaticRuleProvider(domainDataStructure));

            Assert.AreEqual("domainDataStructure", exception.ParamName);
            Assert.Contains("new TldRule(\"*\")", exception.Message);
        }

        [TestMethod]
        public void Constructor_RootWithOtherRule_ThrowsArgumentException()
        {
            var domainDataStructure = new DomainDataStructure("com", new TldRule("com"));

            Assert.ThrowsExactly<ArgumentException>(() => new StaticRuleProvider(domainDataStructure));
        }

        [TestMethod]
        public void Constructor_RootWithRuleAndRules_CanBeParsed()
        {
            var domainDataStructure = new DomainDataStructure("*", new TldRule("*"));
            domainDataStructure.AddRule(new TldRule("co.uk"));

            var domainParser = new DomainParser(new StaticRuleProvider(domainDataStructure));

            Assert.AreEqual("example.co.uk", domainParser.Parse("www.example.co.uk")?.RegistrableDomain);
        }
    }
}
