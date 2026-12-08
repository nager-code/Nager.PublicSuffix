using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nager.PublicSuffix.DomainNormalizers;
using Nager.PublicSuffix.Models;
using Nager.PublicSuffix.Unicode;
using Nager.PublicSuffix.UnitTest.Helpers;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Nager.PublicSuffix.UnitTest
{
    /// <summary>
    /// A domain is converted to its canonical form with the mapping of IDNA (UTS #46) before the rules are applied.
    /// Two notations that a browser resolves to the same domain give the same result, a domain that IDNA rejects is not a domain.
    /// </summary>
    [TestClass]
    public class DomainParserIdnaTest
    {
        private static IEnumerable<(string name, IDomainParser domainParser)> CreateDomainParsers()
        {
            yield return (nameof(UriDomainNormalizer), new DomainParser(PublicSuffixListSnapshot.RuleProvider, new UriDomainNormalizer()));
            yield return (nameof(IdnMappingDomainNormalizer), new DomainParser(PublicSuffixListSnapshot.RuleProvider, new IdnMappingDomainNormalizer()));
        }

        private static void AssertIsNotADomain(string domain)
        {
            foreach (var (name, domainParser) in CreateDomainParsers())
            {
                Assert.IsNull(domainParser.Parse(domain), name);
                Assert.IsFalse(domainParser.IsValidDomain(domain), name);
                Assert.IsFalse(domainParser.TryParse(domain, out var domainInfo), name);
                Assert.IsNull(domainInfo, name);

                //Of an url the host is checked in the same way
                var urlDomainInfo = new DomainParser(PublicSuffixListSnapshot.RuleProvider, new UriDomainNormalizer()).Parse($"https://{domain}/path");
                Assert.IsNull(urlDomainInfo, "Url");
            }

            if (Uri.TryCreate($"https://{domain}/path", UriKind.Absolute, out var uri))
            {
                foreach (var (name, domainParser) in CreateDomainParsers())
                {
                    Assert.IsNull(domainParser.Parse(uri), $"{name} Uri");
                }
            }
        }

        [TestMethod]
        //A fullwidth letter is the same letter for a browser, the rule is co.uk and not uk
        [DataRow("evil.\uFF43\uFF4F.uk", "evil.co.uk", "evil.co.uk", "co.uk")]
        [DataRow("\uFF45\uFF58\uFF41\uFF4D\uFF50\uFF4C\uFF45\uFF0E\uFF43\uFF4F\uFF4D", "example.com", "example.com", "com")]
        [DataRow("www.example.\uFF23\uFF2F.\uFF35\uFF2B", "www.example.co.uk", "example.co.uk", "co.uk")]
        //An invisible character is removed: soft hyphen, zero width space, word joiner and variation selector
        [DataRow("exa\u00ADmple.com", "example.com", "example.com", "com")]
        [DataRow("exa\u200Bmple.com", "example.com", "example.com", "com")]
        [DataRow("exa\u2060mple.com", "example.com", "example.com", "com")]
        [DataRow("exa\uFE0Fmple.com", "example.com", "example.com", "com")]
        [DataRow("example.c\u00ADo.uk", "example.co.uk", "example.co.uk", "co.uk")]
        //Upper case becomes lower case
        [DataRow("M\u00DCNCHEN.de", "m\u00FCnchen.de", "m\u00FCnchen.de", "de")]
        [DataRow("FA\u1E9E.de", "fa\u00DF.de", "fa\u00DF.de", "de")]
        [DataRow("fa\u00DF.de", "fa\u00DF.de", "fa\u00DF.de", "de")]
        [DataRow("\u03A3\u039F\u03A6\u0399\u0391.gr", "\u03C3\u03BF\u03C6\u03B9\u03B1.gr", "\u03C3\u03BF\u03C6\u03B9\u03B1.gr", "gr")]
        [DataRow("\u0130stanbul.com", "i\u0307stanbul.com", "i\u0307stanbul.com", "com")]
        //A letter with a combining mark becomes the composed letter (normalization form C)
        [DataRow("mu\u0308nchen.de", "m\u00FCnchen.de", "m\u00FCnchen.de", "de")]
        [DataRow("MU\u0308NCHEN.de", "m\u00FCnchen.de", "m\u00FCnchen.de", "de")]
        //Not every letter has a composed form in the normalization form C, the nukta of Devanagari stays a character of its own
        [DataRow("www.\u0958.com", "www.\u0915\u093C.com", "\u0915\u093C.com", "com")]
        //A compatibility character is replaced
        [DataRow("\u2167.com", "viii.com", "viii.com", "com")]
        [DataRow("\u338F.com", "kg.com", "kg.com", "com")]
        [DataRow("\u2460.com", "1.com", "1.com", "com")]
        [DataRow("\uFB01sh.com", "fish.com", "fish.com", "com")]
        //A character outside of the Basic Multilingual Plane
        [DataRow("\U0001D41E\U0001D431ample.com", "example.com", "example.com", "com")]
        [DataRow("\U00020000.com", "\U00020000.com", "\U00020000.com", "com")]
        //A rule with characters outside of ASCII
        [DataRow("WWW.\u98DF\u72EE.\u516C\u53F8.CN", "www.\u98DF\u72EE.\u516C\u53F8.cn", "\u98DF\u72EE.\u516C\u53F8.cn", "\u516C\u53F8.cn")]
        [DataRow("www.\u98DF\u72EE\u3002\u516C\u53F8\uFF61cn", "www.\u98DF\u72EE.\u516C\u53F8.cn", "\u98DF\u72EE.\u516C\u53F8.cn", "\u516C\u53F8.cn")]
        //Punycode stays punycode, its digits are case-insensitive
        [DataRow("XN--MNCHEN-3YA.DE", "xn--mnchen-3ya.de", "xn--mnchen-3ya.de", "de")]
        [DataRow("WWW.XN--85X722F.XN--55QX5D.CN", "www.xn--85x722f.xn--55qx5d.cn", "xn--85x722f.xn--55qx5d.cn", "xn--55qx5d.cn")]
        [DataRow("\uFF58\uFF4E\uFF0D\uFF0Dmnchen-3ya.de", "xn--mnchen-3ya.de", "xn--mnchen-3ya.de", "de")]
        public void Parse_NotationOfTheSameDomain_ReturnsCanonicalForm(string domain, string expectedFullyQualifiedDomainName, string expectedRegistrableDomain, string expectedTopLevelDomain)
        {
            foreach (var (name, domainParser) in CreateDomainParsers())
            {
                var domainInfo = domainParser.Parse(domain);

                Assert.IsNotNull(domainInfo, name);
                Assert.AreEqual(expectedFullyQualifiedDomainName, domainInfo.FullyQualifiedDomainName, name);
                Assert.AreEqual(expectedRegistrableDomain, domainInfo.RegistrableDomain, name);
                Assert.AreEqual(expectedTopLevelDomain, domainInfo.TopLevelDomain, name);
                Assert.IsTrue(domainParser.IsValidDomain(domain), name);

                //The canonical form itself gives the same result
                var canonicalDomainInfo = domainParser.Parse(expectedFullyQualifiedDomainName);

                Assert.IsNotNull(canonicalDomainInfo, name);
                Assert.AreEqual(expectedFullyQualifiedDomainName, canonicalDomainInfo.FullyQualifiedDomainName, name);
                Assert.AreEqual(expectedRegistrableDomain, canonicalDomainInfo.RegistrableDomain, name);
                Assert.AreSame(domainInfo.TopLevelDomainRule, canonicalDomainInfo.TopLevelDomainRule, name);
            }

            //An url and an uri are handled like the domain
            var urlDomainParser = new DomainParser(PublicSuffixListSnapshot.RuleProvider, new UriDomainNormalizer());
            var urlDomainInfo = urlDomainParser.Parse($"https://{domain}/path?query");

            Assert.IsNotNull(urlDomainInfo, "Url");
            Assert.AreEqual(expectedFullyQualifiedDomainName, urlDomainInfo.FullyQualifiedDomainName, "Url");
            Assert.AreEqual(expectedRegistrableDomain, urlDomainInfo.RegistrableDomain, "Url");

            foreach (var (name, domainParser) in CreateDomainParsers())
            {
                var uriDomainInfo = domainParser.Parse(new Uri($"https://{domain}/path?query"));

                Assert.IsNotNull(uriDomainInfo, $"{name} Uri");
                Assert.AreEqual(expectedRegistrableDomain, uriDomainInfo.RegistrableDomain, $"{name} Uri");
                Assert.AreEqual(expectedTopLevelDomain, uriDomainInfo.TopLevelDomain, $"{name} Uri");
            }
        }

        [TestMethod]
        //After the mapping a label is empty
        [DataRow("\u00AD.com")]
        [DataRow("example.\u00AD.com")]
        [DataRow("example.\u200B.co.uk")]
        [DataRow("\u00AD")]
        //The mapping gives a character that is not valid in a label: a/c, 1. and a solidus
        [DataRow("\u2100.com")]
        [DataRow("example\u2488com")]
        [DataRow("example.com\uFF0Fpath")]
        [DataRow("exa\u3000mple.com")]
        public void Parse_MappingGivesInvalidDomain_ReturnsNull(string domain)
        {
            AssertIsNotADomain(domain);
        }

        [TestMethod]
        //Not assigned
        [DataRow("exa\u0378mple.com")]
        //Private use
        [DataRow("exa\uE000mple.com")]
        //Replacement character
        [DataRow("exa\uFFFDmple.com")]
        //Ideographic description character
        [DataRow("exa\u2FF0mple.com")]
        //Line separator and the control characters for the text direction
        [DataRow("exa\u2028mple.com")]
        [DataRow("exa\u202Emple.com")]
        [DataRow("exa\u200Emple.com")]
        [DataRow("exa\u2066mple.com")]
        //Tag character
        [DataRow("exa\U000E0041mple.com")]
        //Noncharacter
        [DataRow("exa\uFDD0mple.com")]
        [DataRow("example.\uFFFE.com")]
        public void Parse_DisallowedCharacter_ReturnsNull(string domain)
        {
            AssertIsNotADomain(domain);
        }

        [TestMethod]
        public void Parse_SurrogateWithoutPartner_ReturnsNull()
        {
            foreach (var domain in new[] { "exa\uD800mple.com", "exa\uDC00mple.com", "example.com\uD83D", "\uDE00example.com", "exa\uDE00\uD83Dmple.com" })
            {
                foreach (var (name, domainParser) in CreateDomainParsers())
                {
                    Assert.IsNull(domainParser.Parse(domain), name);
                    Assert.IsFalse(domainParser.IsValidDomain(domain), name);
                }
            }
        }

        [TestMethod]
        //The zero width joiner and the zero width non-joiner are invisible between two Latin letters
        [DataRow("exa\u200Dmple.com")]
        [DataRow("exa\u200Cmple.com")]
        [DataRow("\u200Dexample.com")]
        [DataRow("example\u200C.com")]
        [DataRow("example.c\u200Do.uk")]
        //Without the virama in front of it
        [DataRow("\u0915\u200D\u0937.com")]
        //The non-joiner between an Arabic and a Latin letter
        [DataRow("\u0646\u200Ca.com")]
        public void Parse_JoinerOutsideOfItsContext_ReturnsNull(string domain)
        {
            AssertIsNotADomain(domain);
        }

        [TestMethod]
        //Persian, the non-joiner between two joining letters
        [DataRow("\u0646\u0627\u0645\u0647\u200C\u0627\u06CC.com")]
        //Devanagari, a joiner behind the virama selects the form of the conjunct
        [DataRow("\u0915\u094D\u200D\u0937.com")]
        [DataRow("\u0915\u094D\u200C\u0937.com")]
        public void Parse_JoinerInItsContext_IsPartOfTheDomain(string domain)
        {
            foreach (var (name, domainParser) in CreateDomainParsers())
            {
                var domainInfo = domainParser.Parse(domain);

                Assert.IsNotNull(domainInfo, name);
                Assert.AreEqual(domain, domainInfo.FullyQualifiedDomainName, name);
                Assert.AreEqual(domain, domainInfo.RegistrableDomain, name);

                //Without the joiner it is another domain
                var domainWithoutJoiner = domain.Replace("\u200C", string.Empty).Replace("\u200D", string.Empty);
                Assert.AreEqual(domainWithoutJoiner, domainParser.Parse(domainWithoutJoiner)?.RegistrableDomain, name);
            }
        }

        [TestMethod]
        //A combining mark as first character of a label would be shown on the dot in front of it
        [DataRow("\u0301example.com")]
        [DataRow("www.\u0301example.com")]
        [DataRow("example.\u0308com")]
        [DataRow("\u093Eexample.com")]
        public void Parse_LabelStartsWithCombiningMark_ReturnsNull(string domain)
        {
            AssertIsNotADomain(domain);
        }

        [TestMethod]
        //A label with a letter of a right-to-left script and a Latin letter
        [DataRow("\u05D0a.com")]
        [DataRow("a\u05D0.com")]
        [DataRow("\u0645\u0635\u0631abc.com")]
        //A right-to-left label starts with a letter and ends with a letter or a digit
        [DataRow("1\u05D0.com")]
        [DataRow("\u05D0-.com")]
        [DataRow("-\u05D0.com")]
        [DataRow("\u0661\u0662.com")]
        //European and Arabic digits in one label
        [DataRow("\u05D0\u06611.com")]
        //With one right-to-left label the rule applies to all labels of the domain, a label starts with a letter
        [DataRow("1a.\u05D0.com")]
        [DataRow("_dmarc.\u05D0.com")]
        [DataRow("a-.\u05D0.com")]
        [DataRow("123.\u0645\u0635\u0631")]
        public void Parse_TextDirectionIsAmbiguous_ReturnsNull(string domain)
        {
            AssertIsNotADomain(domain);
        }

        [TestMethod]
        [DataRow("\u05D0\u05D1.com", "\u05D0\u05D1.com")]
        [DataRow("\u05D01.com", "\u05D01.com")]
        [DataRow("\u05D0-\u05D1.com", "\u05D0-\u05D1.com")]
        [DataRow("a1.\u05D0.com", "\u05D0.com")]
        [DataRow("www.example.\u0645\u0635\u0631", "example.\u0645\u0635\u0631")]
        [DataRow("www.\u0645\u062B\u0627\u0644.\u0645\u0635\u0631", "\u0645\u062B\u0627\u0644.\u0645\u0635\u0631")]
        [DataRow("www.example.xn--wgbh1c", "example.xn--wgbh1c")]
        //Without a right-to-left label the rule does not apply
        [DataRow("_dmarc.1a.com", "1a.com")]
        [DataRow("123.a-.com", "a-.com")]
        public void Parse_TextDirectionIsClear_ReturnsDomainInfo(string domain, string expectedRegistrableDomain)
        {
            foreach (var (name, domainParser) in CreateDomainParsers().Where(x => x.name == nameof(IdnMappingDomainNormalizer) || !domain.Contains('_')))
            {
                var domainInfo = domainParser.Parse(domain);

                Assert.IsNotNull(domainInfo, name);
                Assert.AreEqual(domain, domainInfo.FullyQualifiedDomainName, name);
                Assert.AreEqual(expectedRegistrableDomain, domainInfo.RegistrableDomain, name);
            }
        }

        [TestMethod]
        //The digits are not complete
        [DataRow("xn--0.com")]
        [DataRow("xn--mnchen-3y.de")]
        [DataRow("www.xn--zz.co.uk")]
        //Nothing is encoded
        [DataRow("xn--.com")]
        [DataRow("xn--abc-.com")]
        [DataRow("xn--example-.com")]
        //A character outside of ASCII in the encoded label
        [DataRow("xn--tda\u00FC.com")]
        [DataRow("xn--m\u00FCnchen-3ya.de")]
        public void Parse_InvalidPunycode_ReturnsNull(string domain)
        {
            AssertIsNotADomain(domain);
        }

        [TestMethod]
        //An upper case letter, the canonical form is münchen
        [DataRow("m\u00DCnchen")]
        //A fullwidth letter, the canonical form is co
        [DataRow("\uFF43\uFF4F")]
        [DataRow("c\uFF4F")]
        //A soft hyphen and a zero width space, they are removed from a label
        [DataRow("exa\u00ADmple")]
        [DataRow("exa\u200Bmple")]
        //A letter with a combining mark, the canonical form is the composed letter
        [DataRow("mu\u0308nchen")]
        //Not allowed in a label at all
        [DataRow("exa\u200Dmple")]
        [DataRow("\u0301example")]
        [DataRow("exa\u0378mple")]
        [DataRow("\u05D0a")]
        [DataRow("\u0080")]
        //A second prefix
        [DataRow("xn--m\u00FCnchen")]
        public void Parse_PunycodeOfLabelThatIsNotCanonical_ReturnsNull(string label)
        {
            //Punycode is not mapped. A browser rejects such a label, with it a domain would have several notations in punycode.
            var encodedLabel = $"xn--{ReferencePunycodeEncoder.EncodeLabel(label)}";

            AssertIsNotADomain($"{encodedLabel}.com");
            AssertIsNotADomain($"www.{encodedLabel}.co.uk");
            AssertIsNotADomain($"example.{encodedLabel}.uk");
        }

        [TestMethod]
        public void Parse_PunycodeOfCanonicalLabel_ReturnsSameRuleAsUnicode()
        {
            string[] domains =
            [
                "m\u00FCnchen.de",
                "www.fa\u00DF.de",
                "\u98DF\u72EE.\u516C\u53F8.cn",
                "www.\u0645\u062B\u0627\u0644.\u0645\u0635\u0631",
                "\u0646\u0627\u0645\u0647\u200C\u0627\u06CC.com",
                "\u0915\u094D\u200D\u0937.com",
                "\U0001F600.ws",
                "\u03C3\u03BF\u03C6\u03BF\u03C2.gr",
            ];

            foreach (var domain in domains)
            {
                var encodedDomain = ReferencePunycodeEncoder.EncodeDomain(domain);
                Assert.AreNotEqual(domain, encodedDomain);

                foreach (var (name, domainParser) in CreateDomainParsers())
                {
                    var domainInfo = domainParser.Parse(domain);
                    var encodedDomainInfo = domainParser.Parse(encodedDomain);

                    Assert.IsNotNull(domainInfo, $"{name} {domain}");
                    Assert.IsNotNull(encodedDomainInfo, $"{name} {encodedDomain}");
                    Assert.AreEqual(domain, domainInfo.FullyQualifiedDomainName, name);
                    Assert.AreEqual(encodedDomain, encodedDomainInfo.FullyQualifiedDomainName, name);
                    Assert.AreSame(domainInfo.TopLevelDomainRule, encodedDomainInfo.TopLevelDomainRule, $"{name} {domain}");
                    Assert.AreEqual(ReferencePunycodeEncoder.EncodeDomain(domainInfo.RegistrableDomain), encodedDomainInfo.RegistrableDomain, $"{name} {domain}");
                    Assert.AreEqual(ReferencePunycodeEncoder.EncodeDomain(domainInfo.TopLevelDomain), encodedDomainInfo.TopLevelDomain, $"{name} {domain}");
                }
            }
        }

        [TestMethod]
        public void Parse_RuleOfPublicSuffixList_IsCanonical()
        {
            //A rule is compared with the canonical form of a domain, a rule in another notation would never match.
            //The test fails if a new Public Suffix List uses a character that the Unicode tables of the library do not know.
            var failures = new List<string>();
            var internationalizedRuleCount = 0;

            foreach (var rule in PublicSuffixListSnapshot.Rules)
            {
                var suffix = rule.Type == TldRuleType.Wildcard ? rule.Name.Substring(2) : rule.Name;

                if (!IdnaProcessor.TryProcess(suffix, out var mappedSuffix, out var labels))
                {
                    failures.Add($"{rule.Name} is not valid");
                    continue;
                }

                if (mappedSuffix != suffix || string.Join(".", Enumerable.Reverse(labels)) != suffix)
                {
                    failures.Add($"{rule.Name} is not canonical, the canonical form is {UnicodeTestData.Describe(mappedSuffix)}");
                    continue;
                }

                if (suffix.All(x => x < 0x80))
                {
                    continue;
                }

                internationalizedRuleCount++;

                //A domain below the public suffix is found in both notations
                var domain = $"a.b.{suffix}";
                var encodedDomain = ReferencePunycodeEncoder.EncodeDomain(domain);

                foreach (var (name, domainParser) in CreateDomainParsers())
                {
                    var domainInfo = domainParser.Parse(domain);
                    var encodedDomainInfo = domainParser.Parse(encodedDomain);

                    if (domainInfo == null || encodedDomainInfo == null)
                    {
                        failures.Add($"{name}: {domain} or {encodedDomain} is not a domain");
                        continue;
                    }

                    if (!ReferenceEquals(domainInfo.TopLevelDomainRule, encodedDomainInfo.TopLevelDomainRule) ||
                        domainInfo.FullyQualifiedDomainName != domain ||
                        encodedDomainInfo.FullyQualifiedDomainName != encodedDomain ||
                        !domainInfo.TopLevelDomain.EndsWith(suffix, StringComparison.Ordinal))
                    {
                        failures.Add($"{name}: {domain} gives {domainInfo.TopLevelDomain}, {encodedDomain} gives {encodedDomainInfo.TopLevelDomain}");
                    }
                }
            }

            Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.GetRange(0, Math.Min(20, failures.Count))));
            Assert.IsGreaterThan(400, internationalizedRuleCount);
        }

        [TestMethod]
        //The mapping of IDNA replaces the iota subscript with the letter iota, afterwards the breathing mark belongs to the iota
        [DataRow("\u1FB3\u0313.gr", "\u03B1\u1F30.gr")]
        //The composed letter with breathing mark and iota subscript, the breathing mark belongs to the alpha
        [DataRow("\u1F80.gr", "\u1F00\u03B9.gr")]
        [DataRow("mu\u0308nchen.de", "m\u00FCnchen.de")]
        [DataRow("a\u212Ab.com", "akb.com")]
        public void Parse_UrlWithHostThatIsNotNormalized_GivesSameResultAsDomain(string domain, string expectedRegistrableDomain)
        {
            //The Uri class normalizes the host of an url if the operating system provides the Unicode data (ICU).
            //A browser maps the characters first, the library reads the host from the text of the url and does the same on every system.
            foreach (var (name, domainParser) in CreateDomainParsers())
            {
                Assert.AreEqual(expectedRegistrableDomain, domainParser.Parse(domain)?.RegistrableDomain, name);
                Assert.AreEqual(expectedRegistrableDomain, domainParser.Parse(new Uri($"https://{domain}/path"))?.RegistrableDomain, $"{name} Uri");
            }

            var urlDomainParser = new DomainParser(PublicSuffixListSnapshot.RuleProvider, new UriDomainNormalizer());

            foreach (var url in new[]
            {
                $"https://{domain}",
                $"https://{domain}/",
                $"https://{domain}.",
                $"http://{domain}:8080/path",
                $"https://{domain}:",
                $"HTTPS://user:password@{domain}:443/path?query#fragment",
                $"https://user@{domain}?query=https://example.com/",
                $"https://{domain}#fragment@example.com",
                $"https://{domain}/mu\u0308nchen@example.com:80",
                $"https://{domain} ",
                $"https://{domain}/ \t",
            })
            {
                Assert.AreEqual(expectedRegistrableDomain, urlDomainParser.Parse(url)?.RegistrableDomain, UnicodeTestData.Describe(url));
            }
        }

        [TestMethod]
        public void Parse_UrlOfConformanceTest_GivesSameResultAsDomain()
        {
            //A text in its composed and in its decomposed form, the host of an url is handled like the domain
            var failures = new List<string>();
            var testCount = 0;
            var validCount = 0;

            var domainParser = new DomainParser(PublicSuffixListSnapshot.RuleProvider, new UriDomainNormalizer());

            foreach (var (lineNumber, columns) in UnicodeTestData.ReadLines("NormalizationTest.txt"))
            {
                if (columns[0].StartsWith('@'))
                {
                    continue;
                }

                foreach (var column in columns.Take(3).Distinct())
                {
                    testCount++;

                    var domain = $"a{UnicodeTestData.CodePointsToString(column)}b.com";
                    var expected = domainParser.Parse(domain)?.FullyQualifiedDomainName;

                    var urlResult = domainParser.Parse($"https://user@{domain}:443/path")?.FullyQualifiedDomainName;
                    var uriResult = Uri.TryCreate($"https://{domain}/path", UriKind.Absolute, out var uri) ? domainParser.Parse(uri)?.FullyQualifiedDomainName : null;

                    if (urlResult != expected || uriResult != expected)
                    {
                        failures.Add($"line {lineNumber}: {column} gives {UnicodeTestData.Describe(expected)}, as url {UnicodeTestData.Describe(urlResult)} and as uri {UnicodeTestData.Describe(uriResult)}");
                    }

                    if (expected != null)
                    {
                        validCount++;
                    }
                }
            }

            Assert.IsEmpty(failures, $"{failures.Count} failures of {testCount} tests, the first are:{Environment.NewLine}{string.Join(Environment.NewLine, failures.GetRange(0, Math.Min(40, failures.Count)))}");
            Assert.IsGreaterThan(30000, testCount);
            Assert.IsGreaterThan(15000, validCount);
        }

        [TestMethod]
        //The control characters for the text direction, the Uri class removes them from a host
        [DataRow("https://exa\u202Emple.com/")]
        [DataRow("https://exa\u200Emple.com")]
        [DataRow("https://exa\u200Fmple.com:443/path")]
        [DataRow("https://user@\u202Aexample.com\u202C/path")]
        [DataRow("https://m\u00FCnchen\u202D.de")]
        //The Uri class finds the host at another position than the library
        [DataRow("https://m\u00FCnchen.de:80:80/")]
        [DataRow("https://m\u00FCnchen.de:8a/")]
        [DataRow("https://user@m\u00FCnchen.de@example.com/")]
        //The Uri class reads an ip address, in the url it looks like a domain
        [DataRow("https://0x7f.1/m\u00FCnchen")]
        [DataRow("https://127.1/m\u00FCnchen")]
        [DataRow("https://2130706433/m\u00FCnchen")]
        public void Parse_UrlWithHostThatCannotBeRead_ReturnsNull(string url)
        {
            var urlDomainParser = new DomainParser(PublicSuffixListSnapshot.RuleProvider, new UriDomainNormalizer());

            Assert.IsNull(urlDomainParser.Parse(url));
            Assert.IsFalse(urlDomainParser.IsValidDomain(url));

            if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
            {
                foreach (var (name, domainParser) in CreateDomainParsers())
                {
                    Assert.IsNull(domainParser.Parse(uri), name);
                }
            }
        }

        [TestMethod]
        [DataRow("https://www.example.co.uk/m\u00FCnchen")]
        [DataRow("https://WWW.EXAMPLE.CO.UK:443/mu\u0308nchen?query#fragment")]
        [DataRow("https://m\u00FCller@www.example.co.uk/")]
        [DataRow("https://www.example.co.uk\u3002/\u202E")]
        [DataRow("https://www.example.co.uk?m\u00FCnchen@example.com")]
        public void Parse_UrlWithCharacterOutsideOfAsciiBesideTheHost_ReturnsDomainInfo(string url)
        {
            var urlDomainParser = new DomainParser(PublicSuffixListSnapshot.RuleProvider, new UriDomainNormalizer());
            var domainInfo = urlDomainParser.Parse(url);

            Assert.IsNotNull(domainInfo);
            Assert.AreEqual("www.example.co.uk", domainInfo.FullyQualifiedDomainName);
            Assert.AreEqual("example.co.uk", domainInfo.RegistrableDomain);

            foreach (var (name, domainParser) in CreateDomainParsers())
            {
                Assert.AreEqual("example.co.uk", domainParser.Parse(new Uri(url))?.RegistrableDomain, name);
            }
        }

        [TestMethod]
        public void Parse_UriWithoutAuthority_UsesHostOfUriClass()
        {
            foreach (var (name, domainParser) in CreateDomainParsers())
            {
                Assert.AreEqual("example.co.uk", domainParser.Parse(new Uri("mailto:user@www.example.co.uk"))?.RegistrableDomain, name);
                Assert.AreEqual("m\u00FCnchen.de", domainParser.Parse(new Uri("mailto:user@www.M\u00DCNCHEN.de"))?.RegistrableDomain, name);
                Assert.AreEqual("example.co.uk", domainParser.Parse(new Uri("mailto:m\u00FCller@www.example.co.uk"))?.RegistrableDomain, name);

                //The position of the host is not known, the uri is only accepted if the Uri class had no reason to change the host
                Assert.IsNull(domainParser.Parse(new Uri("mailto:user@www.mu\u0308nchen.de")), name);
                Assert.IsNull(domainParser.Parse(new Uri("mailto:user@exa\u202Emple.com")), name);
            }
        }

        [TestMethod]
        public void Parse_MappedDomainIsTooLong_ReturnsNull()
        {
            //One character becomes four characters, the limit of 253 characters applies to the mapped domain
            var label = string.Concat(Enumerable.Repeat("\u2167", 15));
            var domain = string.Join(".", Enumerable.Repeat(label, 3)) + ".com";
            var tooLongDomain = string.Join(".", Enumerable.Repeat(label, 4)) + ".example.com";

            Assert.IsLessThan(100, tooLongDomain.Length);

            foreach (var (name, domainParser) in CreateDomainParsers())
            {
                var domainInfo = domainParser.Parse(domain);

                Assert.IsNotNull(domainInfo, name);
                Assert.AreEqual(186, domainInfo.FullyQualifiedDomainName.Length, name);
                Assert.IsTrue(domainInfo.FullyQualifiedDomainName.StartsWith("viiiviii", StringComparison.Ordinal), name);

                Assert.IsNull(domainParser.Parse(tooLongDomain), name);
                Assert.IsFalse(domainParser.IsValidDomain(tooLongDomain), name);
            }
        }
    }
}
