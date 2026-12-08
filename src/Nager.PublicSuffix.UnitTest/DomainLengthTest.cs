using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nager.PublicSuffix.DomainNormalizers;
using Nager.PublicSuffix.UnitTest.Helpers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Nager.PublicSuffix.UnitTest
{
    /// <summary>
    /// A domain name of the DNS has at most 253 characters, a longer input is not a domain.<para />
    /// The limit also protects against very long inputs, the conversion of an internationalized domain name needs more than linear time.
    /// </summary>
    [TestClass]
    public class DomainLengthTest
    {
        private const int MaximumDomainLength = 253;

        private static IEnumerable<(string name, IDomainParser domainParser)> CreateDomainParsers()
        {
            yield return (nameof(UriDomainNormalizer), new DomainParser(PublicSuffixListSnapshot.RuleProvider, new UriDomainNormalizer()));
            yield return (nameof(IdnMappingDomainNormalizer), new DomainParser(PublicSuffixListSnapshot.RuleProvider, new IdnMappingDomainNormalizer()));
        }

        /// <summary>
        /// Create a domain with the given length that ends with <c>.example.co.uk</c>, no label is longer than 63 characters
        /// </summary>
        private static string CreateDomain(int length)
        {
            const string end = "example.co.uk";
            const int maximumLabelLength = 63;

            var domainBuilder = new StringBuilder();
            var remainingLength = length - end.Length;

            while (remainingLength > 0)
            {
                //A label needs at least one character in front of its dot
                var labelLength = Math.Min(maximumLabelLength, remainingLength - 1);
                if (remainingLength - labelLength - 1 == 1)
                {
                    labelLength--;
                }

                domainBuilder.Append('a', labelLength).Append('.');
                remainingLength -= labelLength + 1;
            }

            var domain = domainBuilder.Append(end).ToString();
            Assert.AreEqual(length, domain.Length);

            return domain;
        }

        [TestMethod]
        [DataRow(100)]
        [DataRow(252)]
        [DataRow(MaximumDomainLength)]
        public void Parse_DomainUpToMaximumLength_ReturnsDomainInfo(int length)
        {
            var domain = CreateDomain(length);

            foreach (var (name, domainParser) in CreateDomainParsers())
            {
                var domainInfo = domainParser.Parse(domain);

                Assert.IsNotNull(domainInfo, name);
                Assert.AreEqual(domain, domainInfo.FullyQualifiedDomainName, name);
                Assert.AreEqual("example.co.uk", domainInfo.RegistrableDomain, name);
                Assert.AreEqual("co.uk", domainInfo.TopLevelDomain, name);

                Assert.IsTrue(domainParser.IsValidDomain(domain), name);
                Assert.IsTrue(domainParser.TryParse(domain, out var tryParseDomainInfo), name);
                Assert.AreEqual(domain, tryParseDomainInfo.FullyQualifiedDomainName, name);

                //The trailing dot of a fully qualified domain name does not count
                Assert.AreEqual(domain, domainParser.Parse($"{domain}.")?.FullyQualifiedDomainName, name);
                Assert.IsTrue(domainParser.IsValidDomain($"{domain}."), name);

                Assert.AreEqual(domain, domainParser.Parse(domain.ToUpperInvariant())?.FullyQualifiedDomainName, name);
            }
        }

        [TestMethod]
        [DataRow(MaximumDomainLength + 1)]
        [DataRow(MaximumDomainLength + 2)]
        [DataRow(1000)]
        [DataRow(100000)]
        public void Parse_DomainLongerThanMaximumLength_ReturnsNull(int length)
        {
            var domain = CreateDomain(length);

            foreach (var (name, domainParser) in CreateDomainParsers())
            {
                Assert.IsNull(domainParser.Parse(domain), name);
                Assert.IsFalse(domainParser.IsValidDomain(domain), name);
                Assert.IsFalse(domainParser.TryParse(domain, out var domainInfo), name);
                Assert.IsNull(domainInfo, name);

                Assert.IsNull(domainParser.Parse($"{domain}."), name);
                Assert.IsFalse(domainParser.IsValidDomain($"{domain}."), name);
            }
        }

        /// <summary>
        /// The limit applies to the host of an url, the url itself can be longer
        /// </summary>
        [TestMethod]
        public void Parse_LongUrlWithUriNormalization_UsesHost()
        {
            var domainParser = new DomainParser(PublicSuffixListSnapshot.RuleProvider, new UriDomainNormalizer());

            var domain = CreateDomain(MaximumDomainLength);
            var path = new string('a', 10000);

            Assert.AreEqual("example.co.uk", domainParser.Parse($"https://www.example.co.uk/{path}?{path}")?.RegistrableDomain);
            Assert.AreEqual(domain, domainParser.Parse($"https://{domain}/{path}")?.FullyQualifiedDomainName);
            Assert.AreEqual(domain, domainParser.Parse($"https://{domain}./{path}")?.FullyQualifiedDomainName);
            Assert.AreEqual(domain, domainParser.Parse(new Uri($"https://{domain}/{path}"))?.FullyQualifiedDomainName);
        }

        [TestMethod]
        [DataRow(MaximumDomainLength + 1)]
        [DataRow(1000)]
        [DataRow(100000)]
        public void Parse_UrlWithHostLongerThanMaximumLength_ReturnsNull(int length)
        {
            var domainParser = new DomainParser(PublicSuffixListSnapshot.RuleProvider, new UriDomainNormalizer());

            var url = $"https://{CreateDomain(length)}/path";

            Assert.IsNull(domainParser.Parse(url));

            //The Uri class itself accepts a host of this length
            if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
            {
                Assert.IsNull(domainParser.Parse(uri));
            }
        }

        /// <summary>
        /// Without the limit the conversion of this input needs more than a minute
        /// </summary>
        [TestMethod]
        [Timeout(30000)]
        [DataRow("xn--mnchen-3ya")]
        [DataRow("m\u00fcnchen")]
        [DataRow("a")]
        public void Parse_VeryLongInput_ReturnsNullWithoutDelay(string label)
        {
            const int inputLength = 4 * 1024 * 1024;

            var domain = string.Join(".", Enumerable.Repeat(label, inputLength / (label.Length + 1))) + ".com";
            var longLabel = string.Concat(Enumerable.Repeat(label, inputLength / label.Length)) + ".com";

            foreach (var (name, domainParser) in CreateDomainParsers())
            {
                foreach (var input in new[] { domain, longLabel, $"https://{domain}/", $"https://{longLabel}/" })
                {
                    Assert.IsNull(domainParser.Parse(input), name);
                    Assert.IsFalse(domainParser.IsValidDomain(input), name);
                    Assert.IsFalse(domainParser.TryParse(input, out _), name);
                }
            }
        }
    }
}
