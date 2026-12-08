using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nager.PublicSuffix.DomainNormalizers;
using Nager.PublicSuffix.Exceptions;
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
        /// <summary>
        /// Official test vectors with a leading dot, the reference returns <c>null</c>.<para />
        /// The <see cref="DomainParser"/> is stricter and rejects the empty label with a <see cref="ParseException"/>.
        /// </summary>
        private static readonly string[] LeadingDotTestVectors =
        [
            ".com",
            ".example",
            ".example.com",
            ".example.example"
        ];

        /// <summary>
        /// Official test vectors with a top level domain that is not part of the list, the reference applies the implicit rule <c>*</c>.<para />
        /// The <see cref="DomainParser"/> only accepts listed top level domains and returns <c>null</c>.
        /// </summary>
        private static readonly string[] UnlistedTopLevelDomainTestVectors =
        [
            "example.example",
            "b.example.example",
            "a.b.example.example"
        ];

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
            if (LeadingDotTestVectors.Contains(domain))
            {
                Assert.IsNull(expectedRegistrableDomain);
                Assert.ThrowsExactly<ParseException>(() => this._domainParser.Parse(domain));
                return;
            }

            if (UnlistedTopLevelDomainTestVectors.Contains(domain))
            {
                Assert.IsNull(this._domainParser.Parse(domain));
                return;
            }

            var domainInfo = this._domainParser.Parse(domain);

            Assert.AreEqual(expectedRegistrableDomain, domainInfo?.RegistrableDomain);
        }

        [TestMethod]
        public void OfficialTestVectors_ContainAllKnownDeviations()
        {
            //Detects a typo in the deviation lists and deviations that are obsolete after an update of test_psl.txt
            var domains = PublicSuffixTestVectors.Load().Select(vector => vector.domain).ToList();

            Assert.IsNotEmpty(domains);

            foreach (var domain in LeadingDotTestVectors.Concat(UnlistedTopLevelDomainTestVectors))
            {
                CollectionAssert.Contains(domains, domain);
            }
        }

        [TestMethod]
        //Trailing dot (fully qualified) and upper case
        [DataRow("example.com.", "example.com")]
        [DataRow("WWW.EXAMPLE.CO.UK", "example.co.uk")]
        //Private rule below an ICANN rule (regression tests for the tree lookup)
        [DataRow("web.co.ke", "web.co.ke")]
        [DataRow("a.b.web.co.ke", "web.co.ke")]
        [DataRow("web.blogspot.co.ke", "web.blogspot.co.ke")]
        [DataRow("a.b.web.blogspot.co.ke", "web.blogspot.co.ke")]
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
        [DataRow("blogspot.co.ke")]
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
            Assert.IsNull(domainInfo.RegistrableDomain);
            Assert.IsNull(domainInfo.Domain);
            Assert.IsNull(domainInfo.Subdomain);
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
                return domainInfo.RegistrableDomain == null && domainInfo.Domain == null && domainInfo.Subdomain == null
                    ? null
                    : $"Expected no registrable domain but got {domainInfo.RegistrableDomain}";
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
