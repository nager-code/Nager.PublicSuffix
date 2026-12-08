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
    }
}
