using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Nager.PublicSuffix.DomainNormalizers;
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
        private static IDomainParser CreateDomainParser(bool useIdnMappingNormalizer)
        {
            //BuildAsync is not called, the rule provider has no rules
            var ruleProvider = new LocalFileRuleProvider("public_suffix_list.dat");
            IDomainNormalizer domainNormalizer = useIdnMappingNormalizer ? new IdnMappingDomainNormalizer() : new UriDomainNormalizer();

            return new DomainParser(ruleProvider, domainNormalizer);
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void Parse_RulesNotLoaded_ThrowsInvalidOperationException(bool useIdnMappingNormalizer)
        {
            var domainParser = CreateDomainParser(useIdnMappingNormalizer);

            var exception = Assert.ThrowsExactly<InvalidOperationException>(() => domainParser.Parse("www.example.com"));

            //The message must tell how to fix the problem
            Assert.Contains("BuildAsync", exception.Message);
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void Parse_UriAndRulesNotLoaded_ThrowsInvalidOperationException(bool useIdnMappingNormalizer)
        {
            var domainParser = CreateDomainParser(useIdnMappingNormalizer);

            Assert.ThrowsExactly<InvalidOperationException>(() => domainParser.Parse(new Uri("https://www.example.com")));
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void IsValidDomain_RulesNotLoaded_ThrowsInvalidOperationException(bool useIdnMappingNormalizer)
        {
            var domainParser = CreateDomainParser(useIdnMappingNormalizer);

            //Missing rules are a usage error and must not be reported as an invalid domain
            Assert.ThrowsExactly<InvalidOperationException>(() => domainParser.IsValidDomain("www.example.com"));
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void TryParse_RulesNotLoaded_ThrowsInvalidOperationException(bool useIdnMappingNormalizer)
        {
            var domainParser = CreateDomainParser(useIdnMappingNormalizer);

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
