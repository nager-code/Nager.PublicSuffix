using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nager.PublicSuffix.DomainNormalizers;
using Nager.PublicSuffix.UnitTest.Helpers;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Nager.PublicSuffix.UnitTest.RealRules
{
    /// <summary>
    /// Tests of the <see cref="DomainParser"/> with the rules of the bundled Public Suffix List snapshot
    /// </summary>
    public abstract class PublicSuffixTest
    {
        private readonly DomainParser _domainParser;

        protected PublicSuffixTest()
        {
            //The snapshot is parsed only once and shared, the parser itself is stateless
            this._domainParser = new DomainParser(PublicSuffixListSnapshot.RuleProvider, this.CreateDomainNormalizer());
        }

        protected abstract IDomainNormalizer CreateDomainNormalizer();

        /// <summary>
        /// Every <c>checkPublicSuffix</c> line of the official test file
        /// https://raw.githubusercontent.com/publicsuffix/list/main/tests/test_psl.txt
        /// </summary>
        public static IEnumerable<object[]> OfficialTestVectors =>
            PublicSuffixTestVectors.Load().Select(vector => new object[] { vector.domain, vector.registrableDomain });

        [TestMethod]
        [DynamicData(nameof(OfficialTestVectors))]
        public void OfficialTestVector(string domain, string expectedRegistrableDomain)
        {
            //Every vector must pass without an exception and without a special case
            var domainInfo = this._domainParser.Parse(domain);

            Assert.AreEqual(expectedRegistrableDomain, domainInfo?.RegistrableDomain);
        }

        [TestMethod]
        public void OfficialTestVectors_AreLoaded()
        {
            //Protects against an empty or truncated test_psl.txt, the file has 78 vectors
            var vectors = PublicSuffixTestVectors.Load().ToList();

            Assert.IsGreaterThan(77, vectors.Count);
        }

        [TestMethod]
        [DataRow("example.example", "example", "example", null)]
        [DataRow("a.b.example.example", "example", "example", "a.b")]
        [DataRow("www.nager.unlisted-tld", "unlisted-tld", "nager", "www")]
        public void Parse_NotListedTopLevelDomain_UsesDefaultRule(
            string domain,
            string expectedTopLevelDomain,
            string expectedDomain,
            string expectedSubdomain)
        {
            var domainInfo = this._domainParser.Parse(domain);

            Assert.IsNotNull(domainInfo);
            Assert.AreEqual("*", domainInfo.TopLevelDomainRule.Name);
            Assert.AreEqual(expectedTopLevelDomain, domainInfo.TopLevelDomain);
            Assert.AreEqual(expectedDomain, domainInfo.Domain);
            Assert.AreEqual(expectedSubdomain, domainInfo.Subdomain);
            Assert.AreEqual($"{expectedDomain}.{expectedTopLevelDomain}", domainInfo.RegistrableDomain);

            //The domain can be split, but it is not valid because the top level domain is not part of the list
            Assert.IsFalse(this._domainParser.IsValidDomain(domain));
            Assert.IsFalse(this._domainParser.TryParse(domain, out _));
        }

        [TestMethod]
        //Trailing dot (fully qualified) and upper case
        [DataRow("example.com.", "example.com")]
        [DataRow("WWW.EXAMPLE.CO.UK", "example.co.uk")]
        //Private rule below an ICANN rule (regression tests for the tree lookup)
        [DataRow("web.co.uk", "web.co.uk")]
        [DataRow("a.b.web.co.uk", "web.co.uk")]
        [DataRow("web.no-ip.co.uk", "web.no-ip.co.uk")]
        [DataRow("a.b.web.no-ip.co.uk", "web.no-ip.co.uk")]
        //Private rules
        [DataRow("foo.blogspot.com", "foo.blogspot.com")]
        [DataRow("www.s3.amazonaws.com", "www.s3.amazonaws.com")]
        //Wildcard rule below a private rule
        [DataRow("bucket.ec2-34-206-8-177.compute-1.amazonaws.com", "bucket.ec2-34-206-8-177.compute-1.amazonaws.com")]
        [DataRow("a.b.test.stg.dev", "b.test.stg.dev")]
        //The parent of a wildcard rule is not a public suffix itself (*.kobe.jp, *.sch.uk)
        [DataRow("kobe.jp", "kobe.jp")]
        [DataRow("sch.uk", "sch.uk")]
        [DataRow("www.essex.sch.uk", "www.essex.sch.uk")]
        //A wildcard exception rule prevails over the wildcard rule (*.yokohama.jp, !city.yokohama.jp)
        [DataRow("foo.city.yokohama.jp", "city.yokohama.jp")]
        [DataRow("foo.other.yokohama.jp", "foo.other.yokohama.jp")]
        public void Parse_RegistrableDomain(string domain, string expectedRegistrableDomain)
        {
            var domainInfo = this._domainParser.Parse(domain);

            Assert.IsNotNull(domainInfo);
            Assert.AreEqual(expectedRegistrableDomain, domainInfo.RegistrableDomain);
        }

        [TestMethod]
        [DataRow("w.bg")]
        [DataRow("bi")]
        [DataRow("info.bo")]
        [DataRow("ns.ca")]
        [DataRow("ha.cn")]
        [DataRow("fm")]
        [DataRow("gmx")]
        [DataRow("hotmail")]
        [DataRow("no-ip.co.uk")]
        [DataRow("cloudfront.net")]
        [DataRow("us-east-1.amazonaws.com")]
        [DataRow("ec2-34-206-8-177.compute-1.amazonaws.com")]
        [DataRow("s3-website.us-east-2.amazonaws.com")]
        [DataRow("test.stg.dev")]
        public void Parse_PublicSuffixOnly_HasNoRegistrableDomain(string publicSuffix)
        {
            var domainInfo = this._domainParser.Parse(publicSuffix);

            Assert.IsNotNull(domainInfo);
            Assert.IsNotNull(domainInfo.TopLevelDomainRule);
            Assert.AreEqual(publicSuffix, domainInfo.TopLevelDomain);
            Assert.AreEqual(publicSuffix, domainInfo.FullyQualifiedDomainName);
            Assert.IsNull(domainInfo.RegistrableDomain);
            Assert.IsNull(domainInfo.Domain);
            Assert.IsNull(domainInfo.Subdomain);

            //A public suffix is not a valid domain
            Assert.IsFalse(this._domainParser.IsValidDomain(publicSuffix));
            Assert.IsFalse(this._domainParser.TryParse(publicSuffix, out _));
        }

        /// <summary>
        /// A public suffix as input is filled like a domain: the top level domain is the public suffix in the notation
        /// of the input, the name of the rule is only available via the rule
        /// </summary>
        [TestMethod]
        [DataRow("co.uk", "co.uk", "co.uk")]
        //Wildcard rule
        [DataRow("essex.sch.uk", "essex.sch.uk", "*.sch.uk")]
        [DataRow("test.kobe.jp", "test.kobe.jp", "*.kobe.jp")]
        //The rule is in unicode notation, the input in unicode or punycode notation
        [DataRow("公司.cn", "公司.cn", "公司.cn")]
        [DataRow("xn--55qx5d.cn", "xn--55qx5d.cn", "公司.cn")]
        //Private rule
        [DataRow("s3.amazonaws.com", "s3.amazonaws.com", "s3.amazonaws.com")]
        public void Parse_PublicSuffixOnly_UsesNotationOfTheDomain(
            string publicSuffix,
            string expectedTopLevelDomain,
            string expectedRuleName)
        {
            var domainInfo = this._domainParser.Parse(publicSuffix);

            Assert.IsNotNull(domainInfo);
            Assert.AreEqual(expectedTopLevelDomain, domainInfo.TopLevelDomain);
            Assert.AreEqual(expectedTopLevelDomain, domainInfo.FullyQualifiedDomainName);
            Assert.AreEqual(expectedRuleName, domainInfo.TopLevelDomainRule.Name);
            Assert.IsNull(domainInfo.RegistrableDomain);
        }

        [TestMethod]
        [DataRow("192.168.1.2")]
        [DataRow("127.0.0.1")]
        [DataRow("[::1]")]
        public void Parse_IpAddress_ReturnsNull(string ipAddress)
        {
            var domainInfo = this._domainParser.Parse(ipAddress);

            Assert.IsNull(domainInfo);
            Assert.IsFalse(this._domainParser.IsValidDomain(ipAddress));
        }

        [TestMethod]
        [DataRow("www.example.com", "com", "example", "www")]
        [DataRow("example.co.uk", "co.uk", "example", null)]
        [DataRow("a.b.example.co.uk", "co.uk", "example", "a.b")]
        //Wildcard exception rule and wildcard rule
        [DataRow("www.city.kobe.jp", "kobe.jp", "city", "www")]
        [DataRow("www.example.test.kobe.jp", "test.kobe.jp", "example", "www")]
        //IDN in unicode and punycode notation
        [DataRow("www.食狮.公司.cn", "公司.cn", "食狮", "www")]
        [DataRow("www.xn--85x722f.xn--55qx5d.cn", "xn--55qx5d.cn", "xn--85x722f", "www")]
        public void Parse_SplitsDomainIntoItsParts(
            string domain,
            string expectedTopLevelDomain,
            string expectedDomain,
            string expectedSubdomain)
        {
            var domainInfo = this._domainParser.Parse(domain);

            Assert.IsNotNull(domainInfo);
            Assert.AreEqual(domain, domainInfo.FullyQualifiedDomainName);
            Assert.AreEqual(expectedTopLevelDomain, domainInfo.TopLevelDomain);
            Assert.AreEqual(expectedDomain, domainInfo.Domain);
            Assert.AreEqual(expectedSubdomain, domainInfo.Subdomain);
            Assert.AreEqual($"{expectedDomain}.{expectedTopLevelDomain}", domainInfo.RegistrableDomain);
        }

        /// <summary>
        /// Verifies the parser against every rule of the list, the expected result is calculated with an
        /// independent implementation of the algorithm from https://publicsuffix.org/list/
        /// </summary>
        [TestMethod]
        public void Parse_EveryRuleOfTheList_MatchesReferenceAlgorithm()
        {
            var rules = PublicSuffixListSnapshot.Rules;
            var referenceAlgorithm = new ReferencePublicSuffixAlgorithm(rules);
            var idnMapping = new IdnMapping();

            var checkedDomains = 0;
            var failures = new List<string>();

            foreach (var rule in rules)
            {
                //The rule itself is a public suffix, one more label is a registrable domain and a further label is a subdomain
                //For a wildcard exception rule the rule itself already is the registrable domain
                var publicSuffix = rule.Name.Replace("*", "nager-wildcard");
                string[] unicodeDomains = [publicSuffix, $"nager-domain.{publicSuffix}", $"nager-sub.nager-domain.{publicSuffix}"];

                foreach (var unicodeDomain in unicodeDomains)
                {
                    var expected = referenceAlgorithm.Evaluate(unicodeDomain);
                    Assert.IsTrue(expected.isListed, $"The reference algorithm found no rule for {unicodeDomain}");

                    var registrableDomainLabelCount = expected.registrableDomain?.Split('.').Length;

                    //IDN rules must give the same result for the unicode and the punycode notation
                    var punycodeDomain = idnMapping.GetAscii(unicodeDomain);
                    var domains = punycodeDomain == unicodeDomain ? [unicodeDomain] : new[] { unicodeDomain, punycodeDomain };

                    foreach (var domain in domains)
                    {
                        checkedDomains++;

                        var failure = this.CompareWithReference(domain, registrableDomainLabelCount);
                        if (failure != null)
                        {
                            failures.Add($"{domain} (rule {rule.Name}): {failure}");
                        }
                    }
                }
            }

            Assert.IsGreaterThan(rules.Count * 3 - 1, checkedDomains);
            Assert.IsEmpty(failures, $"{failures.Count} of {checkedDomains} domains differ, the first are:{Environment.NewLine}{string.Join(Environment.NewLine, failures.Take(20))}");
        }

        private string CompareWithReference(string domain, int? registrableDomainLabelCount)
        {
            DomainInfo domainInfo;

            try
            {
                domainInfo = this._domainParser.Parse(domain);
            }
            catch (Exception exception)
            {
                return $"{exception.GetType().Name} {exception.Message}";
            }

            if (domainInfo == null)
            {
                return "No DomainInfo";
            }

            if (registrableDomainLabelCount == null)
            {
                //The domain is a public suffix
                if (domainInfo.RegistrableDomain != null || domainInfo.Domain != null || domainInfo.Subdomain != null)
                {
                    return $"Expected no registrable domain but got {domainInfo.RegistrableDomain}";
                }

                if (domainInfo.TopLevelDomain != domain)
                {
                    return $"Expected top level domain {domain} but got {domainInfo.TopLevelDomain}";
                }

                if (domainInfo.FullyQualifiedDomainName != domain)
                {
                    return $"Expected fully qualified domain name {domain} but got {domainInfo.FullyQualifiedDomainName}";
                }

                return null;
            }

            var labels = domain.Split('.');
            var subdomainLabelCount = labels.Length - registrableDomainLabelCount.Value;

            var expectedSubdomain = subdomainLabelCount == 0 ? null : string.Join(".", labels.Take(subdomainLabelCount));
            var expectedDomain = labels[subdomainLabelCount];
            var expectedTopLevelDomain = string.Join(".", labels.Skip(subdomainLabelCount + 1));
            var expectedRegistrableDomain = $"{expectedDomain}.{expectedTopLevelDomain}";

            if (domainInfo.RegistrableDomain != expectedRegistrableDomain)
            {
                return $"Expected registrable domain {expectedRegistrableDomain} but got {domainInfo.RegistrableDomain}";
            }

            if (domainInfo.TopLevelDomain != expectedTopLevelDomain)
            {
                return $"Expected top level domain {expectedTopLevelDomain} but got {domainInfo.TopLevelDomain}";
            }

            if (domainInfo.Domain != expectedDomain)
            {
                return $"Expected domain {expectedDomain} but got {domainInfo.Domain}";
            }

            if (domainInfo.Subdomain != expectedSubdomain)
            {
                return $"Expected subdomain {expectedSubdomain} but got {domainInfo.Subdomain}";
            }

            return null;
        }
    }
}
