using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nager.PublicSuffix.DomainNormalizers;
using Nager.PublicSuffix.UnitTest.Helpers;
using System;
using System.Linq;

namespace Nager.PublicSuffix.UnitTest
{
    /// <summary>
    /// The option of the <see cref="DomainNormalizer"/> for the length limits of the DNS:
    /// a label has at most 63 characters and the domain at most 253 characters, both in the ACE form (punycode with the prefix xn--)
    /// </summary>
    [TestClass]
    public class DnsLengthLimitTest
    {
        private static readonly IDomainParser _defaultDomainParser = new DomainParser(PublicSuffixListSnapshot.RuleProvider);
        private static readonly IDomainParser _domainParser = new DomainParser(PublicSuffixListSnapshot.RuleProvider, new DomainNormalizer(checkDnsLengthLimits: true));

        //19 characters in Unicode are 63 characters in the ACE form (xn--...), 20 characters are 64
        private const string HanCharacters = "公司食狮中文网络香港台湾新加坡公司食狮中文";
        private static readonly string HanLabelWithAceLength63 = HanCharacters.Substring(0, 19);
        private static readonly string HanLabelWithAceLength64 = HanCharacters.Substring(0, 20);

        //"a" 55 times and "ü" are 63 characters in the ACE form (xn--aaa...-8yf), "a" 56 times and "ü" are 64
        private static readonly string LatinLabelWithAceLength63 = new string('a', 55) + "ü";
        private static readonly string LatinLabelWithAceLength64 = new string('a', 56) + "ü";

        private static void AssertValid(IDomainParser domainParser, string domain, string expectedRegistrableDomain)
        {
            Assert.AreEqual(expectedRegistrableDomain, domainParser.Parse(domain)?.RegistrableDomain, domain);
            Assert.IsTrue(domainParser.IsValidDomain(domain), domain);
            Assert.IsTrue(domainParser.TryParse(domain, out _), domain);
            Assert.AreEqual(expectedRegistrableDomain, domainParser.Parse(new Uri($"https://{domain}/path"))?.RegistrableDomain, domain);
            Assert.AreEqual(expectedRegistrableDomain, domainParser.Parse($"https://{domain}/path")?.RegistrableDomain, domain);
        }

        private static void AssertInvalid(IDomainParser domainParser, string domain)
        {
            Assert.IsNull(domainParser.Parse(domain), domain);
            Assert.IsFalse(domainParser.IsValidDomain(domain), domain);
            Assert.IsFalse(domainParser.TryParse(domain, out var domainInfo), domain);
            Assert.IsNull(domainInfo, domain);
            Assert.IsNull(domainParser.Parse(new Uri($"https://{domain}/path")), domain);
            Assert.IsNull(domainParser.Parse($"https://{domain}/path"), domain);
        }

        private static string ToAce(string domain)
        {
            return ReferencePunycodeEncoder.EncodeDomain(domain);
        }

        [TestMethod]
        public void TestData_LabelsHaveTheExpectedAceLength()
        {
            Assert.HasCount(63, ToAce(HanLabelWithAceLength63));
            Assert.HasCount(64, ToAce(HanLabelWithAceLength64));
            Assert.HasCount(63, ToAce(LatinLabelWithAceLength63));
            Assert.HasCount(64, ToAce(LatinLabelWithAceLength64));
        }

        [TestMethod]
        public void Parse_AsciiLabelWith63Characters_ReturnsDomainInfo()
        {
            var label = new string('a', 63);

            AssertValid(_domainParser, $"{label}.example.co.uk", "example.co.uk");
            AssertValid(_domainParser, $"www.{label}.co.uk", $"{label}.co.uk");
        }

        [TestMethod]
        public void Parse_AsciiLabelWith64Characters_ReturnsNull()
        {
            var label = new string('a', 64);

            AssertInvalid(_domainParser, $"{label}.example.co.uk");
            AssertInvalid(_domainParser, $"www.{label}.co.uk");
            AssertInvalid(_domainParser, $"{label}.co.uk");
        }

        [TestMethod]
        public void Parse_InternationalizedLabelWithAceLength63_ReturnsDomainInfo()
        {
            AssertValid(_domainParser, $"www.{HanLabelWithAceLength63}.co.uk", $"{HanLabelWithAceLength63}.co.uk");
            AssertValid(_domainParser, $"www.{LatinLabelWithAceLength63}.co.uk", $"{LatinLabelWithAceLength63}.co.uk");

            //The same domain in punycode
            AssertValid(_domainParser, ToAce($"www.{HanLabelWithAceLength63}.co.uk"), ToAce($"{HanLabelWithAceLength63}.co.uk"));
        }

        /// <summary>
        /// The label in Unicode has less than 63 characters, its punycode is longer than the DNS allows
        /// </summary>
        [TestMethod]
        public void Parse_InternationalizedLabelWithAceLength64_ReturnsNull()
        {
            Assert.IsLessThan(63, HanLabelWithAceLength64.Length);
            Assert.IsLessThan(63, LatinLabelWithAceLength64.Length);

            AssertInvalid(_domainParser, $"www.{HanLabelWithAceLength64}.co.uk");
            AssertInvalid(_domainParser, $"{HanLabelWithAceLength64}.example.co.uk");
            AssertInvalid(_domainParser, $"www.{LatinLabelWithAceLength64}.co.uk");
            AssertInvalid(_domainParser, ToAce($"www.{HanLabelWithAceLength64}.co.uk"));

            //An upper case letter is mapped to lower case, the length of the label does not change
            AssertInvalid(_domainParser, $"www.{LatinLabelWithAceLength64.ToUpperInvariant()}.co.uk");
        }

        [TestMethod]
        public void Parse_DomainWithAceLength253_ReturnsDomainInfo()
        {
            var registrableLabel = new string('a', 55);
            var domain = $"{HanLabelWithAceLength63}.{HanLabelWithAceLength63}.{HanLabelWithAceLength63}.{registrableLabel}.co.uk";

            Assert.HasCount(253, ToAce(domain));

            AssertValid(_domainParser, domain, $"{registrableLabel}.co.uk");
            AssertValid(_domainParser, $"{domain}.", $"{registrableLabel}.co.uk");
        }

        /// <summary>
        /// Every label fits into the DNS and the domain in Unicode has less than 253 characters, its ACE form is longer
        /// </summary>
        [TestMethod]
        public void Parse_DomainWithAceLength254_ReturnsNull()
        {
            var registrableLabel = new string('a', 56);
            var domain = $"{HanLabelWithAceLength63}.{HanLabelWithAceLength63}.{HanLabelWithAceLength63}.{registrableLabel}.co.uk";

            Assert.HasCount(254, ToAce(domain));
            Assert.IsLessThan(253, domain.Length);

            AssertInvalid(_domainParser, domain);
            AssertInvalid(_domainParser, $"{domain}.");
        }

        /// <summary>
        /// The default domain normalizer does not check the length of a label, only the length of the domain in the notation of the input
        /// </summary>
        [TestMethod]
        public void Parse_DefaultDomainNormalizer_AcceptsLongLabels()
        {
            var asciiLabel = new string('a', 64);
            AssertValid(_defaultDomainParser, $"www.{asciiLabel}.co.uk", $"{asciiLabel}.co.uk");
            AssertValid(_defaultDomainParser, $"www.{HanLabelWithAceLength64}.co.uk", $"{HanLabelWithAceLength64}.co.uk");

            var registrableLabel = new string('a', 56);
            var domain = $"{HanLabelWithAceLength63}.{HanLabelWithAceLength63}.{HanLabelWithAceLength63}.{registrableLabel}.co.uk";
            AssertValid(_defaultDomainParser, domain, $"{registrableLabel}.co.uk");
        }

        [TestMethod]
        public void TryNormalize_LabelTooLong_ReturnsFalse()
        {
            var domainNormalizer = new DomainNormalizer(checkDnsLengthLimits: true);

            Assert.IsFalse(domainNormalizer.TryNormalize($"www.{HanLabelWithAceLength64}.co.uk", out var normalizedDomain, out var labels));
            Assert.IsNull(normalizedDomain);
            Assert.IsNull(labels);

            Assert.IsTrue(domainNormalizer.TryNormalize($"www.{HanLabelWithAceLength63}.co.uk", out normalizedDomain, out labels));
            Assert.AreEqual($"www.{HanLabelWithAceLength63}.co.uk", normalizedDomain);
            CollectionAssert.AreEqual(new[] { "uk", "co", HanLabelWithAceLength63, "www" }, labels);
        }

        [TestMethod]
        public void Constructor_WithoutArgument_DoesNotCheckTheLengthOfALabel()
        {
            var domain = $"{new string('a', 64)}.com";

            Assert.IsTrue(new DomainNormalizer().TryNormalize(domain, out _, out _));
            Assert.IsTrue(new DomainNormalizer(checkDnsLengthLimits: false).TryNormalize(domain, out _, out _));
            Assert.IsFalse(new DomainNormalizer(checkDnsLengthLimits: true).TryNormalize(domain, out _, out _));
        }

        /// <summary>
        /// A dependency injection container and code that was compiled against an older version use the constructor without parameter
        /// </summary>
        [TestMethod]
        public void Constructor_WithoutParameter_IsPublic()
        {
            Assert.IsNotNull(typeof(DomainNormalizer).GetConstructor(Type.EmptyTypes));
            Assert.AreEqual(2, typeof(DomainNormalizer).GetConstructors().Count(constructor => constructor.IsPublic));
        }
    }
}
