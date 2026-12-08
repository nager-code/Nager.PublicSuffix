using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nager.PublicSuffix.DomainNormalizers;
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
    }
}
