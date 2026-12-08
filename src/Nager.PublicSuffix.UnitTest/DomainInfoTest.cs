using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nager.PublicSuffix.Models;

namespace Nager.PublicSuffix.UnitTest
{
    [TestClass]
    public class DomainInfoTest
    {
        [TestMethod]
        [DataRow("www.example.co.uk", "co.uk", "co.uk", "example", "example.co.uk", "www")]
        [DataRow("example.co.uk", "co.uk", "co.uk", "example", "example.co.uk", null)]
        [DataRow("a.b.example.essex.sch.uk", "*.sch.uk", "essex.sch.uk", "example", "example.essex.sch.uk", "a.b")]
        //A wildcard exception rule, the public suffix is the rule without its left-most label
        [DataRow("www.city.kobe.jp", "!city.kobe.jp", "kobe.jp", "city", "city.kobe.jp", "www")]
        public void Constructor_Domain_SplitsDomainIntoItsParts(
            string fullyQualifiedDomainName,
            string ruleData,
            string expectedTopLevelDomain,
            string expectedDomain,
            string expectedRegistrableDomain,
            string expectedSubdomain)
        {
            var tldRule = new TldRule(ruleData);

            var domainInfo = new DomainInfo(fullyQualifiedDomainName, tldRule);

            Assert.AreEqual(fullyQualifiedDomainName, domainInfo.FullyQualifiedDomainName);
            Assert.AreEqual(expectedTopLevelDomain, domainInfo.TopLevelDomain);
            Assert.AreEqual(expectedDomain, domainInfo.Domain);
            Assert.AreEqual(expectedRegistrableDomain, domainInfo.RegistrableDomain);
            Assert.AreEqual(expectedSubdomain, domainInfo.Subdomain);
            Assert.AreSame(tldRule, domainInfo.TopLevelDomainRule);
        }

        [TestMethod]
        [DataRow("com", "com")]
        [DataRow("co.uk", "co.uk")]
        [DataRow("essex.sch.uk", "*.sch.uk")]
        public void Constructor_PublicSuffix_HasTopLevelDomainButNoRegistrableDomain(string publicSuffix, string ruleData)
        {
            var tldRule = new TldRule(ruleData);

            var domainInfo = new DomainInfo(publicSuffix, tldRule);

            Assert.AreEqual(publicSuffix, domainInfo.FullyQualifiedDomainName);
            Assert.AreEqual(publicSuffix, domainInfo.TopLevelDomain);
            Assert.AreSame(tldRule, domainInfo.TopLevelDomainRule);
            Assert.IsNull(domainInfo.Domain);
            Assert.IsNull(domainInfo.RegistrableDomain);
            Assert.IsNull(domainInfo.Subdomain);
        }
    }
}
