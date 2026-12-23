using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nager.PublicSuffix.DomainNormalizers;
using Nager.PublicSuffix.Models;
using Nager.PublicSuffix.RuleProviders;
using System;
using System.Collections.Generic;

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
        public void DomainNormalizer_Domain_ReturnsLabels(string domain)
        {
            var domainNormalizer = new DomainNormalizer();
            var isValid = domainNormalizer.TryNormalize(domain, out var normalizedDomain, out var labels);

            var expectedLabels = new[] { "com", "microsoft" };
            var expectedNormalizedDomain = "microsoft.com";

            Assert.IsTrue(isValid);
            Assert.AreEqual(expectedNormalizedDomain, normalizedDomain);
            CollectionAssert.AreEqual(expectedLabels, labels);
        }

        //The labels are always in unicode notation, the normalized domain keeps the notation of the input
        [DataRow("xn--frisr-mua.com", "xn--frisr-mua.com")]
        [DataRow("XN--frisr-mua.com", "xn--frisr-mua.com")]
        [DataRow("frisör.com", "frisör.com")]
        [DataRow("FRISÖR.com", "frisör.com")]
        [TestMethod]
        public void DomainNormalizer_InternationalizedDomainName(string domain, string expectedNormalizedDomain)
        {
            var domainNormalizer = new DomainNormalizer();
            var isValid = domainNormalizer.TryNormalize(domain, out var normalizedDomain, out var labels);

            var expectedLabels = new[] { "com", "frisör" };

            Assert.IsTrue(isValid);
            Assert.AreEqual(expectedNormalizedDomain, normalizedDomain);
            CollectionAssert.AreEqual(expectedLabels, labels);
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
            var isValid = domainNormalizer.TryNormalize(domain, out var normalizedDomain, out var labels);

            Assert.IsFalse(isValid);
            Assert.IsNull(normalizedDomain);
            Assert.IsNull(labels);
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
            var isValid = domainNormalizer.TryNormalize(domain, out var normalizedDomain, out var labels);

            Assert.IsFalse(isValid);
            Assert.IsNull(normalizedDomain);
            Assert.IsNull(labels);
        }

        [TestMethod]
        public void DomainNormalizer_UnpairedSurrogate_ReturnsNull()
        {
            var domainNormalizer = new DomainNormalizer();

            foreach (var domain in new[] { "micro\ud83dsoft.com", "micro\ude00soft.com", "micro\ude00\ud83dsoft.com", "microsoft.com\ud83d" })
            {
                var isValid = domainNormalizer.TryNormalize(domain, out var normalizedDomain, out var labels);

                Assert.IsFalse(isValid);
                Assert.IsNull(normalizedDomain);
                Assert.IsNull(labels);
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
            var isValid = domainNormalizer.TryNormalize(domain, out var normalizedDomain, out var labels);

            Assert.IsTrue(isValid);
            Assert.AreEqual("microsoft.com", normalizedDomain);
            CollectionAssert.AreEqual(new[] { "com", "microsoft" }, labels);
        }

        //The host of an url is checked like a domain
        [DataRow("https://microsoft.com../path")]
        [DataRow("https://micro..soft.com/path")]
        [DataRow("https://xn--zz.com/path")]
        [TestMethod]
        public void DomainNormalizer_UrlWithInvalidHost_ReturnsNull(string domain)
        {
            var domainNormalizer = new DomainNormalizer();
            var isValid = domainNormalizer.TryNormalize(domain, out var normalizedDomain, out var labels);

            Assert.IsFalse(isValid);
            Assert.IsNull(normalizedDomain);
            Assert.IsNull(labels);
        }

        //Underscores and hyphens are part of a label (_dmarc), also characters outside of ASCII
        [DataRow("_dmarc.microsoft.com", "_dmarc")]
        [DataRow("-a.microsoft.com", "-a")]
        [DataRow("a-.microsoft.com", "a-")]
        [DataRow("123.microsoft.com", "123")]
        [DataRow("食狮.microsoft.com", "食狮")]
        [DataRow("\ud83d\ude00.microsoft.com", "\ud83d\ude00")]
        [TestMethod]
        public void DomainNormalizer_ValidLabelCharacter_ReturnsLabels(string domain, string expectedLabel)
        {
            var domainNormalizer = new DomainNormalizer();
            var isValid = domainNormalizer.TryNormalize(domain, out var normalizedDomain, out var labels);

            Assert.IsTrue(isValid);
            Assert.AreEqual(domain, normalizedDomain);
            CollectionAssert.AreEqual(new[] { "com", "microsoft", expectedLabel }, labels);
        }

        //A domain is not checked with the host name rules of the Uri class, they depend on the position of an underscore or a hyphen
        [DataRow("mail.dkim1._domainkey.microsoft.com", new[] { "com", "microsoft", "_domainkey", "dkim1", "mail" })]
        [DataRow("double.sub.-microsoft.com", new[] { "com", "-microsoft", "sub", "double" })]
        [TestMethod]
        public void DomainNormalizer_DomainThatTheUriClassRejects_ReturnsLabels(string domain, string[] expectedLabels)
        {
            Assert.IsFalse(Uri.TryCreate($"https://{domain}", UriKind.Absolute, out _));

            var domainNormalizer = new DomainNormalizer();
            var isValid = domainNormalizer.TryNormalize(domain, out var normalizedDomain, out var labels);

            Assert.IsTrue(isValid);
            Assert.AreEqual(domain, normalizedDomain);
            CollectionAssert.AreEqual(expectedLabels, labels);

            //The Uri class decides where the host of an url is, an url that it does not accept is invalid
            Assert.IsFalse(domainNormalizer.TryNormalize($"https://{domain}/path", out _, out _));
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
            var isValid = domainNormalizer.TryNormalize(domain, out var normalizedDomain, out var labels);

            Assert.IsTrue(isValid);
            Assert.AreEqual("microsoft.com", normalizedDomain);
            CollectionAssert.AreEqual(new[] { "com", "microsoft" }, labels);
        }

        [DataRow("\u3002")]
        [DataRow("\uff0e\uff61")]
        [DataRow(".\u3002.")]
        [TestMethod]
        public void DomainNormalizer_OnlyUnicodeLabelSeparators_ReturnsNull(string domain)
        {
            var domainNormalizer = new DomainNormalizer();
            var isValid = domainNormalizer.TryNormalize(domain, out var normalizedDomain, out var labels);

            Assert.IsFalse(isValid);
            Assert.IsNull(normalizedDomain);
            Assert.IsNull(labels);
        }

        /// <summary>
        /// An own domain normalizer that returns the same result for every input
        /// </summary>
        private sealed class FixedDomainNormalizer : IDomainNormalizer
        {
            private readonly bool _isValid;
            private readonly string _normalizedDomain;
            private readonly List<string> _labels;

            public FixedDomainNormalizer(bool isValid, string normalizedDomain, List<string> labels)
            {
                this._isValid = isValid;
                this._normalizedDomain = normalizedDomain;
                this._labels = labels;
            }

            /// <summary>
            /// The inputs of all calls
            /// </summary>
            public List<string> Domains { get; } = new List<string>();

            public bool TryNormalize(string domain, out string normalizedDomain, out List<string> labels)
            {
                this.Domains.Add(domain);

                normalizedDomain = this._normalizedDomain;
                labels = this._labels;

                return this._isValid;
            }
        }

        private static DomainParser CreateDomainParser(IDomainNormalizer domainNormalizer)
        {
            var ruleProvider = new StaticRuleProvider(new List<TldRule> { new TldRule("uk"), new TldRule("co.uk") });

            return new DomainParser(ruleProvider, domainNormalizer);
        }

        [TestMethod]
        public void DomainParser_OwnDomainNormalizer_IsUsedForParse()
        {
            var domainNormalizer = new FixedDomainNormalizer(true, "www.example.co.uk", new List<string> { "uk", "co", "example", "www" });
            var domainParser = CreateDomainParser(domainNormalizer);

            var domainInfo = domainParser.Parse("input");

            Assert.IsNotNull(domainInfo);
            Assert.AreEqual("www.example.co.uk", domainInfo.FullyQualifiedDomainName);
            Assert.AreEqual("example.co.uk", domainInfo.RegistrableDomain);
            Assert.AreEqual("co.uk", domainInfo.TopLevelDomain);
            Assert.IsTrue(domainParser.IsValidDomain("input"));
        }

        [TestMethod]
        public void DomainParser_OwnDomainNormalizerReturnsFalse_ReturnsNull()
        {
            var domainNormalizer = new FixedDomainNormalizer(false, null, null);
            var domainParser = CreateDomainParser(domainNormalizer);

            Assert.IsNull(domainParser.Parse("www.example.co.uk"));
            Assert.IsFalse(domainParser.IsValidDomain("www.example.co.uk"));
            Assert.IsFalse(domainParser.TryParse("www.example.co.uk", out var domainInfo));
            Assert.IsNull(domainInfo);
        }

        //The own domain normalizer gets the host of the uri, also of an url with port, path and a trailing dot
        [DataRow("https://input.example:8443/path?query=1", "input.example")]
        [DataRow("http://input.example./", "input.example.")]
        [DataRow("ftp://input.example", "input.example")]
        [TestMethod]
        public void DomainParser_OwnDomainNormalizer_IsUsedForParseUri(string uri, string expectedHost)
        {
            var domainNormalizer = new FixedDomainNormalizer(true, "www.example.co.uk", new List<string> { "uk", "co", "example", "www" });
            var domainParser = CreateDomainParser(domainNormalizer);

            var domainInfo = domainParser.Parse(new Uri(uri));

            Assert.IsNotNull(domainInfo);
            Assert.AreEqual("www.example.co.uk", domainInfo.FullyQualifiedDomainName);
            Assert.AreEqual("example.co.uk", domainInfo.RegistrableDomain);
            Assert.AreEqual("co.uk", domainInfo.TopLevelDomain);
            CollectionAssert.AreEqual(new[] { expectedHost }, domainNormalizer.Domains);
        }

        /// <summary>
        /// A host with characters outside of ASCII is passed as it is written in the uri, the Uri class changes it depending on the operating system
        /// </summary>
        [TestMethod]
        public void DomainParser_OwnDomainNormalizerAndUnicodeHost_GetsHostAsWritten()
        {
            var domainNormalizer = new FixedDomainNormalizer(true, "www.example.co.uk", new List<string> { "uk", "co", "example", "www" });
            var domainParser = CreateDomainParser(domainNormalizer);

            Assert.IsNotNull(domainParser.Parse(new Uri("https://www.ｍünchen.co.uk/path")));
            CollectionAssert.AreEqual(new[] { "www.ｍünchen.co.uk" }, domainNormalizer.Domains);
        }

        [TestMethod]
        public void DomainParser_OwnDomainNormalizerReturnsFalseForUri_ReturnsNull()
        {
            var domainNormalizer = new FixedDomainNormalizer(false, null, null);
            var domainParser = CreateDomainParser(domainNormalizer);

            Assert.IsNull(domainParser.Parse(new Uri("https://www.example.co.uk/path")));
            CollectionAssert.AreEqual(new[] { "www.example.co.uk" }, domainNormalizer.Domains);
        }

        //An uri without host is not passed to the own domain normalizer
        [TestMethod]
        public void DomainParser_OwnDomainNormalizerAndRelativeUri_ReturnsNull()
        {
            var domainNormalizer = new FixedDomainNormalizer(true, "www.example.co.uk", new List<string> { "uk", "co", "example", "www" });
            var domainParser = CreateDomainParser(domainNormalizer);

            Assert.IsNull(domainParser.Parse(new Uri("/path", UriKind.Relative)));
            Assert.IsEmpty(domainNormalizer.Domains);
        }

        /// <summary>
        /// Parse(Uri) passes the host to the domain normalizer, the result is the same as for the host as input of Parse(string),
        /// with the default and with the DomainNormalizer of the library as second parameter
        /// </summary>
        [DataRow("https://sub.test.co.uk:8443/path?query=1", "sub.test.co.uk")]
        [DataRow("https://www.MÜNCHEN.co.uk/", "www.MÜNCHEN.co.uk")]
        [DataRow("https://www.xn--mnchen-3ya.co.uk./", "www.xn--mnchen-3ya.co.uk.")]
        [DataRow("https://www.example\u3002co\uff0euk/", "www.example\u3002co\uff0euk")]
        [DataRow("https://example.co.uk/", "example.co.uk")]
        [DataRow("https://co.uk/", "co.uk")]
        [DataRow("https://localhost/", "localhost")]
        [DataRow("https://127.0.0.1/", "127.0.0.1")]
        [DataRow("mailto:user@example.co.uk", "example.co.uk")]
        [TestMethod]
        public void DomainParser_ParseUri_SameResultAsParseOfHost(string uri, string host)
        {
            var ruleProvider = new StaticRuleProvider(new List<TldRule> { new TldRule("uk"), new TldRule("co.uk") });

            var expectedDomainInfo = new DomainParser(ruleProvider).Parse(host);

            foreach (var domainParser in new[] { new DomainParser(ruleProvider), new DomainParser(ruleProvider, new DomainNormalizer()) })
            {
                var domainInfo = domainParser.Parse(new Uri(uri));

                Assert.AreEqual(expectedDomainInfo?.FullyQualifiedDomainName, domainInfo?.FullyQualifiedDomainName);
                Assert.AreEqual(expectedDomainInfo?.RegistrableDomain, domainInfo?.RegistrableDomain);
                Assert.AreEqual(expectedDomainInfo?.TopLevelDomain, domainInfo?.TopLevelDomain);
                Assert.AreEqual(expectedDomainInfo?.Subdomain, domainInfo?.Subdomain);
            }
        }

        /// <summary>
        /// An own domain normalizer can return the same list for every call, the domain parser must not change it
        /// </summary>
        [TestMethod]
        public void DomainParser_OwnDomainNormalizerReturnsSameLabels_LabelsAreNotChanged()
        {
            var labels = new List<string> { "uk", "co" };
            var domainNormalizer = new FixedDomainNormalizer(true, "co.uk", labels);
            var domainParser = CreateDomainParser(domainNormalizer);

            for (var i = 0; i < 2; i++)
            {
                var domainInfo = domainParser.Parse("input");

                Assert.IsNotNull(domainInfo);
                Assert.AreEqual("co.uk", domainInfo.TopLevelDomain);
                Assert.AreEqual("co.uk", domainInfo.TopLevelDomainRule.Name);
                Assert.IsNull(domainInfo.RegistrableDomain);
            }

            CollectionAssert.AreEqual(new[] { "uk", "co" }, labels);
        }

        //An own domain normalizer that returns true without a result must not cause an exception
        [DataRow(null, true)]
        [DataRow("www.example.co.uk", false)]
        [TestMethod]
        public void DomainParser_OwnDomainNormalizerReturnsTrueWithoutResult_ReturnsNull(string normalizedDomain, bool withLabels)
        {
            var labels = withLabels ? new List<string> { "uk", "co", "example", "www" } : null;
            var domainNormalizer = new FixedDomainNormalizer(true, normalizedDomain, labels);
            var domainParser = CreateDomainParser(domainNormalizer);

            Assert.IsNull(domainParser.Parse("www.example.co.uk"));
            Assert.IsFalse(domainParser.IsValidDomain("www.example.co.uk"));
        }
    }
}
