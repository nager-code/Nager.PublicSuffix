using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nager.PublicSuffix.Models;
using Nager.PublicSuffix.UnitTest.Helpers;
using System;
using System.Reflection;

namespace Nager.PublicSuffix.UnitTest
{
    [TestClass]
    public class DomainInfoTest
    {
        [TestMethod]
        [DataRow("www.example.co.uk", "co.uk", "co.uk", "example", "example.co.uk", "www")]
        [DataRow("example.co.uk", "co.uk", "co.uk", "example", "example.co.uk", null)]
        [DataRow("a.b.example.essex.sch.uk", "*.sch.uk", "essex.sch.uk", "example", "example.essex.sch.uk", "a.b")]
        //A wildcard exception rule, the public suffix is the rule without its left-most label
        [DataRow("www.city.kobe.jp", "!city.kobe.jp", "kobe.jp", "city", "city.kobe.jp", "www")]
        public void Constructor_Domain_SplitsDomainIntoItsParts(
            string fullyQualifiedDomainName,
            string ruleData,
            string expectedTopLevelDomain,
            string expectedDomain,
            string expectedRegistrableDomain,
            string expectedSubdomain)
        {
            var tldRule = new TldRule(ruleData);

            var domainInfo = new DomainInfo(fullyQualifiedDomainName, tldRule);

            Assert.AreEqual(fullyQualifiedDomainName, domainInfo.FullyQualifiedDomainName);
            Assert.AreEqual(expectedTopLevelDomain, domainInfo.TopLevelDomain);
            Assert.AreEqual(expectedDomain, domainInfo.Domain);
            Assert.AreEqual(expectedRegistrableDomain, domainInfo.RegistrableDomain);
            Assert.AreEqual(expectedSubdomain, domainInfo.Subdomain);
            Assert.AreSame(tldRule, domainInfo.TopLevelDomainRule);
        }

        [TestMethod]
        [DataRow("com", "com")]
        [DataRow("co.uk", "co.uk")]
        [DataRow("essex.sch.uk", "*.sch.uk")]
        public void Constructor_PublicSuffix_HasTopLevelDomainButNoRegistrableDomain(string publicSuffix, string ruleData)
        {
            var tldRule = new TldRule(ruleData);

            var domainInfo = new DomainInfo(publicSuffix, tldRule);

            Assert.AreEqual(publicSuffix, domainInfo.FullyQualifiedDomainName);
            Assert.AreEqual(publicSuffix, domainInfo.TopLevelDomain);
            Assert.AreSame(tldRule, domainInfo.TopLevelDomainRule);
            Assert.IsNull(domainInfo.Domain);
            Assert.IsNull(domainInfo.RegistrableDomain);
            Assert.IsNull(domainInfo.Subdomain);
        }

        [TestMethod]
        public void Constructor_WithoutFullyQualifiedDomainName_ThrowsArgumentNullException()
        {
            var exception = Assert.ThrowsExactly<ArgumentNullException>(() => new DomainInfo(null, new TldRule("com")));

            Assert.AreEqual("fullyQualifiedDomainName", exception.ParamName);
        }

        [TestMethod]
        public void Constructor_EmptyFullyQualifiedDomainName_ThrowsArgumentException()
        {
            var exception = Assert.ThrowsExactly<ArgumentException>(() => new DomainInfo(string.Empty, new TldRule("com")));

            Assert.AreEqual("fullyQualifiedDomainName", exception.ParamName);
        }

        [TestMethod]
        public void Constructor_WithoutRule_ThrowsArgumentNullException()
        {
            var exception = Assert.ThrowsExactly<ArgumentNullException>(() => new DomainInfo("www.example.com", null));

            Assert.AreEqual("tldRule", exception.ParamName);
        }

        //The domain cannot end with the public suffix of the rule
        [TestMethod]
        [DataRow("uk", "co.uk")]
        [DataRow("sch.uk", "*.sch.uk")]
        [DataRow("jp", "!city.kobe.jp")]
        public void Constructor_DomainWithFewerLabelsThanPublicSuffix_ThrowsArgumentException(string fullyQualifiedDomainName, string ruleData)
        {
            var exception = Assert.ThrowsExactly<ArgumentException>(() => new DomainInfo(fullyQualifiedDomainName, new TldRule(ruleData)));

            Assert.AreEqual("fullyQualifiedDomainName", exception.ParamName);
        }

        /// <summary>
        /// The nullable annotations are part of the api, a caller does not have to check the properties that are always available
        /// </summary>
        [TestMethod]
        [DataRow(nameof(DomainInfo.FullyQualifiedDomainName), NullabilityState.NotNull)]
        [DataRow(nameof(DomainInfo.TopLevelDomain), NullabilityState.NotNull)]
        [DataRow(nameof(DomainInfo.TopLevelDomainRule), NullabilityState.NotNull)]
        [DataRow(nameof(DomainInfo.Domain), NullabilityState.Nullable)]
        [DataRow(nameof(DomainInfo.RegistrableDomain), NullabilityState.Nullable)]
        [DataRow(nameof(DomainInfo.Subdomain), NullabilityState.Nullable)]
        public void Properties_NullableAnnotation_MatchesTheContract(string propertyName, NullabilityState expectedState)
        {
            var property = typeof(DomainInfo).GetProperty(propertyName);

            var nullabilityInfo = new NullabilityInfoContext().Create(property);

            Assert.AreEqual(expectedState, nullabilityInfo.ReadState);
            Assert.IsNull(property.SetMethod, "A domain info cannot be changed");
        }

        [TestMethod]
        public void Constructor_OnlyOneWithDomainAndRule_IsAvailable()
        {
            var constructors = typeof(DomainInfo).GetConstructors();

            Assert.HasCount(1, constructors);
            Assert.HasCount(2, constructors[0].GetParameters());
        }

        /// <summary>
        /// Every result of the parser has the properties that are declared as not nullable
        /// </summary>
        [TestMethod]
        public void Parse_AllRulesOfTheList_ResultHasAllRequiredProperties()
        {
            var domainParser = new DomainParser(PublicSuffixListSnapshot.RuleProvider);
            var resultCount = 0;

            foreach (var rule in PublicSuffixListSnapshot.Rules)
            {
                var publicSuffix = rule.Name.Replace("*", "a");

                foreach (var domain in new[] { publicSuffix, $"example.{publicSuffix}", $"www.example.{publicSuffix}" })
                {
                    var domainInfo = domainParser.Parse(domain);
                    if (domainInfo == null)
                    {
                        continue;
                    }

                    resultCount++;

                    Assert.AreEqual(domain, domainInfo.FullyQualifiedDomainName);
                    Assert.IsFalse(string.IsNullOrEmpty(domainInfo.TopLevelDomain), domain);
                    Assert.IsNotNull(domainInfo.TopLevelDomainRule, domain);
                }
            }

            Assert.IsGreaterThan(PublicSuffixListSnapshot.Rules.Count * 2, resultCount);
        }
    }
}
