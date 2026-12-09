using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nager.PublicSuffix.Models;
using Nager.PublicSuffix.RuleProviders;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Nager.PublicSuffix.UnitTest.DemoRules
{
    /// <summary>
    /// Tests of the <see cref="IDomainParser"/> with a small rule set that contains every rule type
    /// </summary>
    [TestClass]
    public class DomainParserTest
    {
        private readonly IDomainParser _domainParser;

        public DomainParserTest()
        {
            var rules = new List<TldRule>
            {
                new TldRule("com"),
                new TldRule("de"),
                new TldRule("net"),
                new TldRule("at"),
                new TldRule("uk"),
                new TldRule("co.uk"),
                new TldRule("*.sch.uk"),
                new TldRule("*.ck"),
                new TldRule("!www.ck")
            };

            this._domainParser = this.GetDomainParser(rules);
        }

        private IDomainParser GetDomainParser(List<TldRule> rules)
        {
            var ruleProvider = new StaticRuleProvider(rules);

            return new DomainParser(ruleProvider);
        }

        [TestMethod]
        //Normal rules
        [DataRow("test.com", "test", "com", null, "com")]
        [DataRow("test.co.uk", "test", "co.uk", null, "co.uk")]
        [DataRow("sub.test.co.uk", "test", "co.uk", "sub", "co.uk")]
        [DataRow("a.b.test.co.uk", "test", "co.uk", "a.b", "co.uk")]
        [DataRow("co.at", "co", "at", null, "at")]
        //The parent of a wildcard rule is not a public suffix itself
        [DataRow("sch.uk", "sch", "uk", null, "uk")]
        //Wildcard rules
        [DataRow("test1.test2.sch.uk", "test1", "test2.sch.uk", null, "*.sch.uk")]
        [DataRow("sub.test1.test2.sch.uk", "test1", "test2.sch.uk", "sub", "*.sch.uk")]
        [DataRow("sub.test.other.ck", "test", "other.ck", "sub", "*.ck")]
        //Wildcard exception rules
        [DataRow("www.ck", "www", "ck", null, "www.ck")]
        [DataRow("sub.www.ck", "www", "ck", "sub", "www.ck")]
        public void Parse_ValidDomain_ReturnsDomainInfo(
            string domain,
            string expectedDomain,
            string expectedTopLevelDomain,
            string expectedSubdomain,
            string expectedRuleName)
        {
            var domainInfo = this._domainParser.Parse(domain);

            Assert.IsNotNull(domainInfo);
            Assert.AreEqual(domain, domainInfo.FullyQualifiedDomainName);
            Assert.AreEqual(expectedDomain, domainInfo.Domain);
            Assert.AreEqual(expectedTopLevelDomain, domainInfo.TopLevelDomain);
            Assert.AreEqual($"{expectedDomain}.{expectedTopLevelDomain}", domainInfo.RegistrableDomain);
            Assert.AreEqual(expectedSubdomain, domainInfo.Subdomain);
            Assert.AreEqual(expectedRuleName, domainInfo.TopLevelDomainRule.Name);
        }

        [TestMethod]
        [DataRow("TEST.Com", "test.com")]
        [DataRow("Sub.Test.CO.UK", "test.co.uk")]
        [DataRow("test.com.", "test.com")]
        [DataRow("sub.test.co.uk.", "test.co.uk")]
        public void Parse_UpperCaseOrTrailingDot_IsNormalized(string domain, string expectedRegistrableDomain)
        {
            var domainInfo = this._domainParser.Parse(domain);

            Assert.IsNotNull(domainInfo);
            Assert.AreEqual(expectedRegistrableDomain, domainInfo.RegistrableDomain);
        }

        /// <summary>
        /// Rules and domains are compared independent of the current culture, with the turkish culture
        /// a culture sensitive lower case of I is the dotless ı
        /// </summary>
        [TestMethod]
        [DataRow("example.info", "example.info", "info")]
        [DataRow("EXAMPLE.INFO", "example.info", "info")]
        [DataRow("www.IKEA.kiwi", "www.ikea.kiwi", "*.kiwi")]
        [DataRow("ikea.kiwi", null, "*.kiwi")]
        public void Parse_TurkishCulture_MatchesUpperCaseRules(string domain, string expectedRegistrableDomain, string expectedRuleName)
        {
            var currentCulture = CultureInfo.CurrentCulture;
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");

            try
            {
                var rules = new List<TldRule>
                {
                    new TldRule("INFO"),
                    new TldRule("*.KIWI")
                };

                var domainParser = this.GetDomainParser(rules);
                var domainInfo = domainParser.Parse(domain);

                Assert.IsNotNull(domainInfo);
                Assert.AreEqual(expectedRuleName, domainInfo.TopLevelDomainRule.Name);
                Assert.AreEqual(expectedRegistrableDomain, domainInfo.RegistrableDomain);
            }
            finally
            {
                CultureInfo.CurrentCulture = currentCulture;
            }
        }

        [TestMethod]
        [DataRow("com")]
        [DataRow("uk")]
        [DataRow("co.uk")]
        public void Parse_OnlyTopLevelDomain_HasNoRegistrableDomain(string topLevelDomain)
        {
            var domainInfo = this._domainParser.Parse(topLevelDomain);

            Assert.IsNotNull(domainInfo);
            Assert.AreEqual(topLevelDomain, domainInfo.TopLevelDomain);
            Assert.AreEqual(topLevelDomain, domainInfo.FullyQualifiedDomainName);
            Assert.AreEqual(topLevelDomain, domainInfo.TopLevelDomainRule.Name);
            Assert.IsNull(domainInfo.RegistrableDomain);
            Assert.IsNull(domainInfo.Domain);
            Assert.IsNull(domainInfo.Subdomain);
        }

        [TestMethod]
        [DataRow("test.sch.uk", "*.sch.uk")]
        [DataRow("test.ck", "*.ck")]
        public void Parse_OnlyWildcardTopLevelDomain_HasNoRegistrableDomain(string topLevelDomain, string expectedRuleName)
        {
            var domainInfo = this._domainParser.Parse(topLevelDomain);

            Assert.IsNotNull(domainInfo);
            Assert.AreEqual(TldRuleType.Wildcard, domainInfo.TopLevelDomainRule.Type);
            Assert.AreEqual(expectedRuleName, domainInfo.TopLevelDomainRule.Name);

            //The top level domain is the public suffix of the domain and not the name of the rule
            Assert.AreEqual(topLevelDomain, domainInfo.TopLevelDomain);
            Assert.AreEqual(topLevelDomain, domainInfo.FullyQualifiedDomainName);
            Assert.IsNull(domainInfo.RegistrableDomain);
            Assert.IsNull(domainInfo.Domain);
            Assert.IsNull(domainInfo.Subdomain);
        }

        [TestMethod]
        [DataRow("CO.UK", "co.uk")]
        [DataRow("co.uk.", "co.uk")]
        [DataRow("TEST.Sch.Uk", "test.sch.uk")]
        public void Parse_OnlyTopLevelDomainNotNormalized_IsNormalizedLikeADomain(string topLevelDomain, string expectedTopLevelDomain)
        {
            var domainInfo = this._domainParser.Parse(topLevelDomain);

            Assert.IsNotNull(domainInfo);
            Assert.AreEqual(expectedTopLevelDomain, domainInfo.TopLevelDomain);
            Assert.AreEqual(expectedTopLevelDomain, domainInfo.FullyQualifiedDomainName);
            Assert.IsNull(domainInfo.RegistrableDomain);
        }

        //The trailing dot of a fully qualified domain name is not part of the domain
        [TestMethod]
        [DataRow("http://www.test.co.uk./path", "www.test.co.uk", "test.co.uk", "co.uk", "test", "www")]
        [DataRow("https://test.com.", "test.com", "test.com", "com", "test", null)]
        [DataRow("https://SUB.Test.Sch.UK.:8443/", "sub.test.sch.uk", "sub.test.sch.uk", "test.sch.uk", "sub", null)]
        [DataRow("https://Test.Sch.UK./", "test.sch.uk", null, "test.sch.uk", null, null)]
        [DataRow("https://co.uk./", "co.uk", null, "co.uk", null, null)]
        [DataRow("https://sub.domain.example./", "sub.domain.example", "domain.example", "example", "domain", "sub")]
        public void Parse_UriWithTrailingDot_ReturnsSameResultAsWithoutTrailingDot(
            string url,
            string expectedFullyQualifiedDomainName,
            string expectedRegistrableDomain,
            string expectedTopLevelDomain,
            string expectedDomain,
            string expectedSubdomain)
        {
            var domainInfo = this._domainParser.Parse(new Uri(url));

            Assert.IsNotNull(domainInfo);
            Assert.AreEqual(expectedFullyQualifiedDomainName, domainInfo.FullyQualifiedDomainName);
            Assert.AreEqual(expectedRegistrableDomain, domainInfo.RegistrableDomain);
            Assert.AreEqual(expectedTopLevelDomain, domainInfo.TopLevelDomain);
            Assert.AreEqual(expectedDomain, domainInfo.Domain);
            Assert.AreEqual(expectedSubdomain, domainInfo.Subdomain);

            //The string with the same host gives the same result
            var domainInfoOfString = this._domainParser.Parse(new Uri(url).Host);

            Assert.IsNotNull(domainInfoOfString);
            Assert.AreEqual(domainInfoOfString.FullyQualifiedDomainName, domainInfo.FullyQualifiedDomainName);
            Assert.AreEqual(domainInfoOfString.RegistrableDomain, domainInfo.RegistrableDomain);
            Assert.AreEqual(domainInfoOfString.TopLevelDomain, domainInfo.TopLevelDomain);
            Assert.AreSame(domainInfoOfString.TopLevelDomainRule, domainInfo.TopLevelDomainRule);
        }

        //The Uri class splits the host at the label separators of IDNA (。 ． ｡), the result uses a full stop
        [TestMethod]
        [DataRow("https://www.test\u3002co.uk/path", "www.test.co.uk", "test.co.uk", "co.uk")]
        [DataRow("https://www\uff0etest\uff61co\u3002uk", "www.test.co.uk", "test.co.uk", "co.uk")]
        [DataRow("https://test.com\u3002/", "test.com", "test.com", "com")]
        public void Parse_UriWithUnicodeLabelSeparator_ReturnsSameResultAsWithFullStop(
            string url,
            string expectedFullyQualifiedDomainName,
            string expectedRegistrableDomain,
            string expectedTopLevelDomain)
        {
            var domainInfo = this._domainParser.Parse(new Uri(url));

            Assert.IsNotNull(domainInfo);
            Assert.AreEqual(expectedFullyQualifiedDomainName, domainInfo.FullyQualifiedDomainName);
            Assert.AreEqual(expectedRegistrableDomain, domainInfo.RegistrableDomain);
            Assert.AreEqual(expectedTopLevelDomain, domainInfo.TopLevelDomain);
        }

        [TestMethod]
        public void Parse_UriWithInvalidCharacterInHost_ReturnsNull()
        {
            //No-break space
            var domainInfo = this._domainParser.Parse(new Uri("https://te\u00a0st.com/"));

            Assert.IsNull(domainInfo);
        }

        [TestMethod]
        [DataRow("https://co.uk/path", "co.uk", "co.uk")]
        [DataRow("https://test.sch.uk", "test.sch.uk", "*.sch.uk")]
        public void Parse_UriWithOnlyTopLevelDomain_HasNoRegistrableDomain(string url, string expectedTopLevelDomain, string expectedRuleName)
        {
            var domainInfo = this._domainParser.Parse(new Uri(url));

            Assert.IsNotNull(domainInfo);
            Assert.AreEqual(expectedTopLevelDomain, domainInfo.TopLevelDomain);
            Assert.AreEqual(expectedTopLevelDomain, domainInfo.FullyQualifiedDomainName);
            Assert.AreEqual(expectedRuleName, domainInfo.TopLevelDomainRule.Name);
            Assert.IsNull(domainInfo.RegistrableDomain);
            Assert.IsNull(domainInfo.Domain);
            Assert.IsNull(domainInfo.Subdomain);
        }

        [TestMethod]
        [DataRow("example")]
        //Only a wildcard rule exists below ck, ck itself is not listed
        [DataRow("ck")]
        public void Parse_OnlyNotListedTopLevelDomain_ReturnsNull(string domain)
        {
            var domainInfo = this._domainParser.Parse(domain);

            Assert.IsNull(domainInfo);
        }

        /// <summary>
        /// If no rule matches, the implicit rule <c>*</c> of the Public Suffix List algorithm prevails
        /// </summary>
        [TestMethod]
        [DataRow("domain.example", "domain", "example", null)]
        [DataRow("unlisted.domain.example", "domain", "example", "unlisted")]
        [DataRow("ripe.86aa", "ripe", "86aa", null)]
        public void Parse_NotListedTopLevelDomain_UsesDefaultRule(
            string domain,
            string expectedDomain,
            string expectedTopLevelDomain,
            string expectedSubdomain)
        {
            var domainInfo = this._domainParser.Parse(domain);

            Assert.IsNotNull(domainInfo);
            Assert.AreEqual("*", domainInfo.TopLevelDomainRule.Name);
            Assert.AreEqual(domain, domainInfo.FullyQualifiedDomainName);
            Assert.AreEqual(expectedDomain, domainInfo.Domain);
            Assert.AreEqual(expectedTopLevelDomain, domainInfo.TopLevelDomain);
            Assert.AreEqual($"{expectedDomain}.{expectedTopLevelDomain}", domainInfo.RegistrableDomain);
            Assert.AreEqual(expectedSubdomain, domainInfo.Subdomain);
        }

        [TestMethod]
        [DataRow("192.168.1.2")]
        [DataRow("127.0.0.1")]
        [DataRow("[::1]")]
        public void Parse_IpAddress_ReturnsNull(string ipAddress)
        {
            var domainInfo = this._domainParser.Parse(ipAddress);

            Assert.IsNull(domainInfo);
        }

        [TestMethod]
        [DataRow("http://192.168.1.2/")]
        [DataRow("https://127.0.0.1:8443/path")]
        [DataRow("http://[::1]/")]
        public void Parse_UriWithIpAddress_ReturnsNull(string url)
        {
            var domainInfo = this._domainParser.Parse(new Uri(url));

            Assert.IsNull(domainInfo);
        }

        [TestMethod]
        [DataRow(".com")]
        [DataRow(".ripe.net")]
        [DataRow(".sub.ripe.net")]
        [DataRow(".domain.example")]
        public void Parse_LeadingDot_ReturnsNull(string domain)
        {
            var domainInfo = this._domainParser.Parse(domain);

            Assert.IsNull(domainInfo);
        }

        [TestMethod]
        [DataRow(null)]
        [DataRow("")]
        [DataRow(" ")]
        [DataRow(".")]
        public void Parse_NoDomain_ReturnsNull(string domain)
        {
            var domainInfo = this._domainParser.Parse(domain);

            Assert.IsNull(domainInfo);
        }

        [TestMethod]
        [DataRow("sub..ripe.net")]
        [DataRow("ripe..net")]
        [DataRow("sub...ripe.net")]
        public void Parse_EmptyLabelInsideDomain_ReturnsNull(string domain)
        {
            //An invalid domain gives null and no exception, like an empty label at the begin
            var domainInfo = this._domainParser.Parse(domain);

            Assert.IsNull(domainInfo);
            Assert.IsFalse(this._domainParser.IsValidDomain(domain));
        }

        [TestMethod]
        public void Parse_UriWithoutHost_ReturnsNull()
        {
            Assert.IsNull(this._domainParser.Parse((Uri)null));
            Assert.IsNull(this._domainParser.Parse(new Uri("/path/only", UriKind.Relative)));
            Assert.IsNull(this._domainParser.Parse(new Uri("file:///path/only")));
        }

        [TestMethod]
        [DataRow("https://sub.test.co.uk", "test.co.uk", "sub")]
        [DataRow("https://sub.test.co.uk:8443/path?query=1#fragment", "test.co.uk", "sub")]
        [DataRow("http://TEST.com/", "test.com", null)]
        [DataRow("ftp://user@www.ck/file.txt", "www.ck", null)]
        public void Parse_Uri_ReturnsDomainInfo(string url, string expectedRegistrableDomain, string expectedSubdomain)
        {
            var domainInfo = this._domainParser.Parse(new Uri(url));

            Assert.IsNotNull(domainInfo);
            Assert.AreEqual(expectedRegistrableDomain, domainInfo.RegistrableDomain);
            Assert.AreEqual(expectedSubdomain, domainInfo.Subdomain);
        }

        [TestMethod]
        [DataRow("nager.at")]
        [DataRow("ripe.net")]
        [DataRow("sub.ripe.net")]
        [DataRow("österreich.at")]
        [DataRow("xn--sterreich-z7a.at")]
        [DataRow("RIPE.NET")]
        [DataRow("test.co.uk")]
        [DataRow("test1.test2.sch.uk")]
        [DataRow("www.ck")]
        public void IsValidDomain_ValidDomain_ReturnsTrue(string domain)
        {
            var isValid = this._domainParser.IsValidDomain(domain);

            Assert.IsTrue(isValid);
        }

        [TestMethod]
        //No domain
        [DataRow(null)]
        [DataRow("")]
        [DataRow(".")]
        //An url is not a domain
        [DataRow("http://ripe.net")]
        [DataRow("https://ripe.net")]
        [DataRow("ftp://ripe.net")]
        [DataRow("ripe.net/path")]
        [DataRow("ripe.net:443")]
        [DataRow("test@ripe.net")]
        //Invalid characters or empty labels
        [DataRow("....ripe.net")]
        [DataRow(".ripe.net")]
        [DataRow("sub..ripe.net")]
        [DataRow("ripe..net")]
        [DataRow("*.ripe.net")]
        [DataRow(" ripe.net")]
        //An ip address is not a domain
        [DataRow("192.168.1.2")]
        [DataRow("[::1]")]
        //Top level domain is missing or not listed
        [DataRow("test")]
        [DataRow("ripe.86aa")]
        [DataRow("ripe.example")]
        //Only a top level domain
        [DataRow("net")]
        [DataRow("co.uk")]
        [DataRow("test.sch.uk")]
        public void IsValidDomain_InvalidDomain_ReturnsFalse(string domain)
        {
            var isValid = this._domainParser.IsValidDomain(domain);

            Assert.IsFalse(isValid);
        }

        [TestMethod]
        public void TryParse_WithValidDomain_ReturnsDomainInfo()
        {
            var success = this._domainParser.TryParse("sub.ripe.net", out var domainInfo);

            Assert.IsTrue(success);
            Assert.IsNotNull(domainInfo);
            Assert.AreEqual("ripe.net", domainInfo.RegistrableDomain);
            Assert.AreEqual("sub", domainInfo.Subdomain);
        }

        [TestMethod]
        [DataRow("ripe.net")]
        [DataRow("sub.ripe.net")]
        [DataRow("SUB.RIPE.NET")]
        [DataRow("a.b.test.co.uk")]
        [DataRow("sub.test1.test2.sch.uk")]
        [DataRow("sub.www.ck")]
        public void TryParse_WithValidDomain_ReturnsSameResultAsParse(string domain)
        {
            var expectedDomainInfo = this._domainParser.Parse(domain);

            var success = this._domainParser.TryParse(domain, out var domainInfo);

            Assert.IsTrue(success);
            Assert.IsTrue(this._domainParser.IsValidDomain(domain));
            Assert.IsNotNull(expectedDomainInfo);
            Assert.IsNotNull(domainInfo);
            Assert.AreEqual(expectedDomainInfo.FullyQualifiedDomainName, domainInfo.FullyQualifiedDomainName);
            Assert.AreEqual(expectedDomainInfo.RegistrableDomain, domainInfo.RegistrableDomain);
            Assert.AreEqual(expectedDomainInfo.TopLevelDomain, domainInfo.TopLevelDomain);
            Assert.AreEqual(expectedDomainInfo.Domain, domainInfo.Domain);
            Assert.AreEqual(expectedDomainInfo.Subdomain, domainInfo.Subdomain);
            Assert.AreSame(expectedDomainInfo.TopLevelDomainRule, domainInfo.TopLevelDomainRule);
        }

        [TestMethod]
        [DataRow(null)]
        [DataRow("")]
        [DataRow("ripe.86aa")]
        [DataRow("https://ripe.net")]
        [DataRow(".ripe.net")]
        [DataRow("sub..ripe.net")]
        [DataRow("net")]
        [DataRow("co.uk")]
        [DataRow("test.sch.uk")]
        [DataRow("sub.test.unlisted")]
        [DataRow("192.168.1.2")]
        public void TryParse_WithInvalidDomain_ReturnsFalse(string domain)
        {
            var success = this._domainParser.TryParse(domain, out var domainInfo);

            Assert.IsFalse(success);
            Assert.IsNull(domainInfo);
            Assert.IsFalse(this._domainParser.IsValidDomain(domain));
        }
    }
}
