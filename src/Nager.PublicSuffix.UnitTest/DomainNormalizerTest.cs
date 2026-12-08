using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nager.PublicSuffix.DomainNormalizers;
using System;

namespace Nager.PublicSuffix.UnitTest
{
    [TestClass]
    public class DomainNormalizerTest
    {
        [DataRow("microsoft.com")]
        [DataRow("Microsoft.com")]
        [DataRow("MICROSOFT.COM")]
        [DataRow("microsoft.com.")]
        [DataRow("HTTPS://microsoft.com")]
        [DataRow("HTTPS://Microsoft.com")]
        [DataRow("HTTPS://MICROSOFT.COM")]
        [TestMethod]
        public void DomainNormalizer_Domain_ReturnsParts(string domain)
        {
            var domainNormalizer = new DomainNormalizer();
            var domainParts = domainNormalizer.PartlyNormalizeDomainAndExtractFullyNormalizedParts(domain, out var partlyNormalizedDomain);

            var expectedDomainParts = new[] { "com", "microsoft" };
            var expectedPartlyNormalizedDomain = "microsoft.com";

            Assert.AreEqual(expectedPartlyNormalizedDomain, partlyNormalizedDomain);
            CollectionAssert.AreEqual(expectedDomainParts, domainParts);
        }

        //The parts are always in unicode notation, the partly normalized domain keeps the notation of the input
        [DataRow("xn--frisr-mua.com", "xn--frisr-mua.com")]
        [DataRow("XN--frisr-mua.com", "xn--frisr-mua.com")]
        [DataRow("frisör.com", "frisör.com")]
        [DataRow("FRISÖR.com", "frisör.com")]
        [TestMethod]
        public void DomainNormalizer_InternationalizedDomainName(string domain, string expectedPartlyNormalizedDomain)
        {
            var domainNormalizer = new DomainNormalizer();
            var domainParts = domainNormalizer.PartlyNormalizeDomainAndExtractFullyNormalizedParts(domain, out var partlyNormalizedDomain);

            var expectedDomainParts = new[] { "com", "frisör" };

            Assert.AreEqual(expectedPartlyNormalizedDomain, partlyNormalizedDomain);
            CollectionAssert.AreEqual(expectedDomainParts, domainParts);
        }

        [DataRow(null)]
        [DataRow("")]
        [DataRow(" ")]
        [DataRow(".")]
        [DataRow("...")]
        [TestMethod]
        public void DomainNormalizer_NoDomain_ReturnsNull(string domain)
        {
            var domainNormalizer = new DomainNormalizer();
            var domainParts = domainNormalizer.PartlyNormalizeDomainAndExtractFullyNormalizedParts(domain, out var partlyNormalizedDomain);

            Assert.IsNull(domainParts);
            Assert.IsNull(partlyNormalizedDomain);
        }

        //Without the scheme http or https the input must be a domain, a host with port or path is not split into labels
        [DataRow("microsoft.com/path")]
        [DataRow("microsoft.com:443")]
        [DataRow("microsoft.com?query")]
        [DataRow("microsoft.com#fragment")]
        [DataRow("user@microsoft.com")]
        [DataRow("user:password@microsoft.com")]
        [DataRow("micro soft.com")]
        [DataRow("microsoft.com ")]
        [DataRow(" microsoft.com")]
        [DataRow("micro\tsoft.com")]
        [DataRow("microsoft.com\n")]
        [DataRow("*.microsoft.com")]
        [DataRow("micro!soft.com")]
        [DataRow("micro%20soft.com")]
        [DataRow("micro\u00a0soft.com")]
        [DataRow("xn--frisr-mua.com/path")]
        [DataRow("ftp://microsoft.com")]
        [DataRow("//microsoft.com")]
        [DataRow("https://micro\u00a0soft.com")]
        [DataRow("https://")]
        [DataRow("https://./path")]
        //The port of an url consists of digits
        [DataRow("https://microsoft.com:443.")]
        [TestMethod]
        public void DomainNormalizer_InvalidCharacter_ReturnsNull(string domain)
        {
            var domainNormalizer = new DomainNormalizer();
            var domainParts = domainNormalizer.PartlyNormalizeDomainAndExtractFullyNormalizedParts(domain, out var partlyNormalizedDomain);

            Assert.IsNull(domainParts);
            Assert.IsNull(partlyNormalizedDomain);
        }

        [TestMethod]
        public void DomainNormalizer_UnpairedSurrogate_ReturnsNull()
        {
            var domainNormalizer = new DomainNormalizer();

            foreach (var domain in new[] { "micro\ud83dsoft.com", "micro\ude00soft.com", "micro\ude00\ud83dsoft.com", "microsoft.com\ud83d" })
            {
                var domainParts = domainNormalizer.PartlyNormalizeDomainAndExtractFullyNormalizedParts(domain, out var partlyNormalizedDomain);

                Assert.IsNull(domainParts);
                Assert.IsNull(partlyNormalizedDomain);
            }
        }

        //Of an url with the scheme http or https the host is used
        [DataRow("https://microsoft.com/path")]
        [DataRow("http://microsoft.com:8080")]
        [DataRow("https://user:password@microsoft.com:8443/path?query#fragment")]
        [DataRow("https://microsoft.com./path")]
        [DataRow("HTTP://MICROSOFT.COM/")]
        //Only the host is checked, the path can end with dots
        [DataRow("https://microsoft.com/path.")]
        [DataRow("https://microsoft.com/path..")]
        [DataRow("https://microsoft.com?query..")]
        [TestMethod]
        public void DomainNormalizer_UrlWithScheme_UsesHost(string domain)
        {
            var domainNormalizer = new DomainNormalizer();
            var domainParts = domainNormalizer.PartlyNormalizeDomainAndExtractFullyNormalizedParts(domain, out var partlyNormalizedDomain);

            Assert.AreEqual("microsoft.com", partlyNormalizedDomain);
            CollectionAssert.AreEqual(new[] { "com", "microsoft" }, domainParts);
        }

        //The host of an url is checked like a domain
        [DataRow("https://microsoft.com../path")]
        [DataRow("https://micro..soft.com/path")]
        [DataRow("https://xn--zz.com/path")]
        [TestMethod]
        public void DomainNormalizer_UrlWithInvalidHost_ReturnsNull(string domain)
        {
            var domainNormalizer = new DomainNormalizer();
            var domainParts = domainNormalizer.PartlyNormalizeDomainAndExtractFullyNormalizedParts(domain, out var partlyNormalizedDomain);

            Assert.IsNull(domainParts);
            Assert.IsNull(partlyNormalizedDomain);
        }

        //Underscores and hyphens are part of a label (_dmarc), also characters outside of ASCII
        [DataRow("_dmarc.microsoft.com", "_dmarc")]
        [DataRow("-a.microsoft.com", "-a")]
        [DataRow("a-.microsoft.com", "a-")]
        [DataRow("123.microsoft.com", "123")]
        [DataRow("食狮.microsoft.com", "食狮")]
        [DataRow("\ud83d\ude00.microsoft.com", "\ud83d\ude00")]
        [TestMethod]
        public void DomainNormalizer_ValidLabelCharacter_ReturnsParts(string domain, string expectedLabel)
        {
            var domainNormalizer = new DomainNormalizer();
            var domainParts = domainNormalizer.PartlyNormalizeDomainAndExtractFullyNormalizedParts(domain, out var partlyNormalizedDomain);

            Assert.AreEqual(domain, partlyNormalizedDomain);
            CollectionAssert.AreEqual(new[] { "com", "microsoft", expectedLabel }, domainParts);
        }

        //A domain is not checked with the host name rules of the Uri class, they depend on the position of an underscore or a hyphen
        [DataRow("mail.dkim1._domainkey.microsoft.com", new[] { "com", "microsoft", "_domainkey", "dkim1", "mail" })]
        [DataRow("double.sub.-microsoft.com", new[] { "com", "-microsoft", "sub", "double" })]
        [TestMethod]
        public void DomainNormalizer_DomainThatTheUriClassRejects_ReturnsParts(string domain, string[] expectedDomainParts)
        {
            Assert.IsFalse(Uri.TryCreate($"https://{domain}", UriKind.Absolute, out _));

            var domainNormalizer = new DomainNormalizer();
            var domainParts = domainNormalizer.PartlyNormalizeDomainAndExtractFullyNormalizedParts(domain, out var partlyNormalizedDomain);

            Assert.AreEqual(domain, partlyNormalizedDomain);
            CollectionAssert.AreEqual(expectedDomainParts, domainParts);

            //The Uri class decides where the host of an url is, an url that it does not accept is invalid
            Assert.IsNull(domainNormalizer.PartlyNormalizeDomainAndExtractFullyNormalizedParts($"https://{domain}/path", out _));
        }

        //The label separators of IDNA (。 ． ｡) are handled like a full stop
        [DataRow("microsoft\u3002com")]
        [DataRow("microsoft\uff0ecom")]
        [DataRow("microsoft\uff61com")]
        [DataRow("microsoft.com\u3002")]
        [DataRow("MICROSOFT\u3002COM\uff0e")]
        [DataRow("https://microsoft\u3002com\uff0e/path")]
        [TestMethod]
        public void DomainNormalizer_UnicodeLabelSeparator_IsHandledLikeFullStop(string domain)
        {
            var domainNormalizer = new DomainNormalizer();
            var domainParts = domainNormalizer.PartlyNormalizeDomainAndExtractFullyNormalizedParts(domain, out var partlyNormalizedDomain);

            Assert.AreEqual("microsoft.com", partlyNormalizedDomain);
            CollectionAssert.AreEqual(new[] { "com", "microsoft" }, domainParts);
        }

        [DataRow("\u3002")]
        [DataRow("\uff0e\uff61")]
        [DataRow(".\u3002.")]
        [TestMethod]
        public void DomainNormalizer_OnlyUnicodeLabelSeparators_ReturnsNull(string domain)
        {
            var domainNormalizer = new DomainNormalizer();
            var domainParts = domainNormalizer.PartlyNormalizeDomainAndExtractFullyNormalizedParts(domain, out var partlyNormalizedDomain);

            Assert.IsNull(domainParts);
            Assert.IsNull(partlyNormalizedDomain);
        }
    }
}
