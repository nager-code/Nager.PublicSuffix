using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nager.PublicSuffix.Models;
using Nager.PublicSuffix.RuleProviders;
using System;
using System.Collections.Generic;

namespace Nager.PublicSuffix.UnitTest
{
    // The Uri class of .NET applies own rules to a host name, they depend on the position of an underscore or a hyphen.
    // Up to version 3 the default domain normalizer validated a domain with the Uri class, a second domain normalizer existed
    // for consumers who are only interested in the rules of the PublicSuffix list.
    // Since version 4 there is only one domain normalizer and it does not validate a domain with the Uri class.
    // These tests contain the domains that the two domain normalizers handled in a different way.
    [TestClass]
    public class NormalizationVariationTest
    {
        private IDomainParser _domainParser;

        [TestInitialize()]
        public void Initialize()
        {
            var rules = new List<TldRule>
            {
                new TldRule("com")
            };

            var ruleProvider = new StaticRuleProvider(rules);

            this._domainParser = new DomainParser(ruleProvider);
        }

        [TestMethod]
        public void UnderscoreBasedVariationsValid()
        {
            // Some online services require the creation of DNS CNAME records for "DomainKeys Identified Mail" (DKIM) which
            // may have values formatted like
            // mail-this-that-co-uk.dkim1._domainkey.firebasemail.com
            // selector1-this.co.uk._domainkey.that.onmicrosoft.com

            // these domains are also valid for the Uri class
            this.PerformParsingCheck("_abc.def.ghi.jkl.com", "jkl.com");
            this.PerformParsingCheck("abc._def.ghi.jkl.com", "jkl.com");
            this.PerformParsingCheck("def._ghi.jkl.com", "jkl.com");
        }

        [TestMethod]
        public void UnderscoreBasedVariationsRejectedByUriClass()
        {
            // The Uri class treats this domain as invalid although def._ghi.jkl.com is valid.
            // It can't be correct that adding abc. in front of a valid domain makes it invalid
            Assert.IsFalse(Uri.TryCreate("https://abc.def._ghi.jkl.com", UriKind.Absolute, out _));

            this.PerformParsingCheck("abc.def._ghi.jkl.com", "jkl.com");
        }

        [TestMethod]
        public void SingleWordTest()
        {
            this.PerformParsingCheck("singleword", null);
        }

        [TestMethod]
        public void SimpleNumberTest()
        {
            // The Uri class transforms 12345 to 0.0.48.57 because 12345 = (48 * 256) + (57 * 1)
            // The domain normalizer does not do this, the input is a single label that is not part of the list
            this.PerformParsingCheck("12345", null);
        }

        [TestMethod]
        public void DashBasedVariationsValid()
        {
            // these domains are also valid for the Uri class
            this.PerformParsingCheck("-example.com", "-example.com");
            // The top level domains -com, com- and -com- are not part of the list, the implicit rule * prevails
            this.PerformParsingCheck("example.-com", "example.-com");
            this.PerformParsingCheck("example.com-", "example.com-");
            this.PerformParsingCheck("example.-com-", "example.-com-");

            this.PerformParsingCheck("sub.-example.com", "-example.com");
            this.PerformParsingCheck("sub.example.com-", "example.com-");

            this.PerformParsingCheck("double.sub.example.com-", "example.com-");
        }

        [TestMethod]
        public void DashBasedVariationsRejectedByUriClass()
        {
            // Adding sub domains to these examples demonstrates how the Uri validation behaves in an unexpected way.
            // For example "sub.-example.com" is valid but "double.sub.-example.com" is not.
            Assert.IsFalse(Uri.TryCreate("https://double.sub.-example.com", UriKind.Absolute, out _));

            this.PerformParsingCheck("sub.example.-com", "example.-com");
            this.PerformParsingCheck("sub.example.-com-", "example.-com-");
            this.PerformParsingCheck("double.sub.-example.com", "-example.com");
            this.PerformParsingCheck("double.sub.example.-com", "example.-com");
            this.PerformParsingCheck("double.sub.example.-com-", "example.-com-");
        }

        private void PerformParsingCheck(string domain, string expectedRegistrableDomain)
        {
            var domainData = this._domainParser.Parse(domain);
            if (domainData == null)
            {
                Assert.IsNull(expectedRegistrableDomain, $"The domain parser produced null instead of {expectedRegistrableDomain} from {domain}");
            }
            else
            {
                Assert.AreEqual(expectedRegistrableDomain, domainData.RegistrableDomain, $"The domain parser produced {domainData.RegistrableDomain} instead of {expectedRegistrableDomain ?? "null"} from {domain}");
            }
        }
    }
}
