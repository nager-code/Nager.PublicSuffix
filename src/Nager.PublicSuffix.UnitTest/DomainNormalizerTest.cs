using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nager.PublicSuffix.DomainNormalizers;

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
        public void UriDomainNormalizerTest(string domain)
        {
            var domainNormalizer = new UriDomainNormalizer();
            var domainParts = domainNormalizer.PartlyNormalizeDomainAndExtractFullyNormalizedParts(domain, out var partlyNormalizedDomain);

            var expectedDomainParts = new[] { "com", "microsoft" };
            var expectedPartlyNormalizedDomain = "microsoft.com";

            Assert.AreEqual(expectedPartlyNormalizedDomain, partlyNormalizedDomain);
            CollectionAssert.AreEqual(expectedDomainParts, domainParts);
        }

        [DataRow("microsoft.com")]
        [DataRow("Microsoft.com")]
        [DataRow("MICROSOFT.COM")]
        [DataRow("microsoft.com.")]
        [TestMethod]
        public void IdnMappingDomainNormalizerTest(string domain)
        {
            var domainNormalizer = new IdnMappingDomainNormalizer();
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
        [TestMethod]
        public void UriDomainNormalizer_InternationalizedDomainName(string domain, string expectedPartlyNormalizedDomain)
        {
            var domainNormalizer = new UriDomainNormalizer();
            var domainParts = domainNormalizer.PartlyNormalizeDomainAndExtractFullyNormalizedParts(domain, out var partlyNormalizedDomain);

            var expectedDomainParts = new[] { "com", "frisör" };

            Assert.AreEqual(expectedPartlyNormalizedDomain, partlyNormalizedDomain);
            CollectionAssert.AreEqual(expectedDomainParts, domainParts);
        }

        [DataRow("xn--frisr-mua.com", "xn--frisr-mua.com")]
        [DataRow("XN--frisr-mua.com", "xn--frisr-mua.com")]
        [DataRow("frisör.com", "frisör.com")]
        [DataRow("FRISÖR.com", "frisör.com")]
        [TestMethod]
        public void IdnMappingDomainNormalizer_InternationalizedDomainName(string domain, string expectedPartlyNormalizedDomain)
        {
            var domainNormalizer = new IdnMappingDomainNormalizer();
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
        public void UriDomainNormalizer_NoDomain_ReturnsNull(string domain)
        {
            var domainNormalizer = new UriDomainNormalizer();
            var domainParts = domainNormalizer.PartlyNormalizeDomainAndExtractFullyNormalizedParts(domain, out var partlyNormalizedDomain);

            Assert.IsNull(domainParts);
            Assert.IsNull(partlyNormalizedDomain);
        }

        [DataRow(null)]
        [DataRow("")]
        [DataRow(" ")]
        [DataRow(".")]
        [DataRow("...")]
        [TestMethod]
        public void IdnMappingDomainNormalizer_NoDomain_ReturnsNull(string domain)
        {
            var domainNormalizer = new IdnMappingDomainNormalizer();
            var domainParts = domainNormalizer.PartlyNormalizeDomainAndExtractFullyNormalizedParts(domain, out var partlyNormalizedDomain);

            Assert.IsNull(domainParts);
            Assert.IsNull(partlyNormalizedDomain);
        }

        //The normalizer accepts only a domain, an url or a host with port is not split into labels
        [DataRow("https://microsoft.com")]
        [DataRow("microsoft.com/path")]
        [DataRow("microsoft.com:443")]
        [DataRow("user@microsoft.com")]
        [DataRow("micro soft.com")]
        [DataRow("microsoft.com ")]
        [DataRow(" microsoft.com")]
        [DataRow("micro\tsoft.com")]
        [DataRow("*.microsoft.com")]
        [DataRow("micro!soft.com")]
        [DataRow("micro%20soft.com")]
        [DataRow("micro\u00a0soft.com")]
        [DataRow("xn--frisr-mua.com/path")]
        [TestMethod]
        public void IdnMappingDomainNormalizer_InvalidCharacter_ReturnsNull(string domain)
        {
            var domainNormalizer = new IdnMappingDomainNormalizer();
            var domainParts = domainNormalizer.PartlyNormalizeDomainAndExtractFullyNormalizedParts(domain, out var partlyNormalizedDomain);

            Assert.IsNull(domainParts);
            Assert.IsNull(partlyNormalizedDomain);
        }

        [TestMethod]
        public void IdnMappingDomainNormalizer_UnpairedSurrogate_ReturnsNull()
        {
            var domainNormalizer = new IdnMappingDomainNormalizer();

            foreach (var domain in new[] { "micro\ud83dsoft.com", "micro\ude00soft.com", "micro\ude00\ud83dsoft.com", "microsoft.com\ud83d" })
            {
                var domainParts = domainNormalizer.PartlyNormalizeDomainAndExtractFullyNormalizedParts(domain, out var partlyNormalizedDomain);

                Assert.IsNull(domainParts);
                Assert.IsNull(partlyNormalizedDomain);
            }
        }

        //Underscores and hyphens are part of a label (_dmarc), also characters outside of ASCII
        [DataRow("_dmarc.microsoft.com", "_dmarc")]
        [DataRow("-a.microsoft.com", "-a")]
        [DataRow("a-.microsoft.com", "a-")]
        [DataRow("123.microsoft.com", "123")]
        [DataRow("食狮.microsoft.com", "食狮")]
        [DataRow("\ud83d\ude00.microsoft.com", "\ud83d\ude00")]
        [TestMethod]
        public void IdnMappingDomainNormalizer_ValidLabelCharacter_ReturnsParts(string domain, string expectedLabel)
        {
            var domainNormalizer = new IdnMappingDomainNormalizer();
            var domainParts = domainNormalizer.PartlyNormalizeDomainAndExtractFullyNormalizedParts(domain, out var partlyNormalizedDomain);

            Assert.AreEqual(domain, partlyNormalizedDomain);
            CollectionAssert.AreEqual(new[] { "com", "microsoft", expectedLabel }, domainParts);
        }
    }
}
