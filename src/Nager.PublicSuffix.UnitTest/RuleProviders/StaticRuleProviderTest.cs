using Microsoft.VisualStudio.TestTools.UnitTesting;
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

            Assert.IsTrue(await ruleProvider.BuildAsync(cancellationToken: this.TestContext.CancellationToken));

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
            Assert.ThrowsExactly<ArgumentNullException>(() => new StaticRuleProvider((DomainDataStructure)null));
        }
    }
}
