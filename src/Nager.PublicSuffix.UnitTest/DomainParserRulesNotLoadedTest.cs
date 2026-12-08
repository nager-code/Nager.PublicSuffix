using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Nager.PublicSuffix.Extensions;
using Nager.PublicSuffix.Models;
using Nager.PublicSuffix.RuleProviders;
using System;

namespace Nager.PublicSuffix.UnitTest
{
    /// <summary>
    /// Tests of the <see cref="DomainParser"/> with a rule provider whose rules are not loaded
    /// </summary>
    [TestClass]
    public class DomainParserRulesNotLoadedTest
    {
        private static IDomainParser CreateDomainParser()
        {
            //BuildAsync is not called, the rule provider has no rules
            var ruleProvider = new LocalFileRuleProvider("public_suffix_list.dat");

            return new DomainParser(ruleProvider);
        }

        [TestMethod]
        public void Parse_RulesNotLoaded_ThrowsInvalidOperationException()
        {
            var domainParser = CreateDomainParser();

            var exception = Assert.ThrowsExactly<InvalidOperationException>(() => domainParser.Parse("www.example.com"));

            //The message must tell how to fix the problem
            Assert.Contains("BuildAsync", exception.Message);
        }

        [TestMethod]
        public void Parse_UriAndRulesNotLoaded_ThrowsInvalidOperationException()
        {
            var domainParser = CreateDomainParser();

            Assert.ThrowsExactly<InvalidOperationException>(() => domainParser.Parse(new Uri("https://www.example.com")));
        }

        [TestMethod]
        public void IsValidDomain_RulesNotLoaded_ThrowsInvalidOperationException()
        {
            var domainParser = CreateDomainParser();

            //Missing rules are a usage error and must not be reported as an invalid domain
            Assert.ThrowsExactly<InvalidOperationException>(() => domainParser.IsValidDomain("www.example.com"));
        }

        [TestMethod]
        public void TryParse_RulesNotLoaded_ThrowsInvalidOperationException()
        {
            var domainParser = CreateDomainParser();

            Assert.ThrowsExactly<InvalidOperationException>(() => domainParser.TryParse("www.example.com", out _));
        }

        [TestMethod]
        public void Constructor_WithoutRuleProvider_ThrowsArgumentNullException()
        {
            var exception = Assert.ThrowsExactly<ArgumentNullException>(() => new DomainParser(null));

            Assert.AreEqual("ruleProvider", exception.ParamName);
        }

        /// <summary>
        /// An own rule provider can return a DomainDataStructure without the rule * at the root,
        /// the message must not tell to call BuildAsync in this case
        /// </summary>
        [TestMethod]
        public void Parse_RootWithoutRule_ThrowsInvalidOperationException()
        {
            var domainDataStructure = new DomainDataStructure("*");
            domainDataStructure.AddRule(new TldRule("com"));

            var ruleProviderMock = new Mock<IRuleProvider>();
            ruleProviderMock.Setup(ruleProvider => ruleProvider.GetDomainDataStructure()).Returns(domainDataStructure);

            var domainParser = new DomainParser(ruleProviderMock.Object);

            var exception = Assert.ThrowsExactly<InvalidOperationException>(() => domainParser.Parse("www.example.com"));

            Assert.DoesNotContain("BuildAsync", exception.Message);
            Assert.Contains("root", exception.Message);
        }
    }
}
