using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nager.PublicSuffix.UnitTest.Helpers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Nager.PublicSuffix.UnitTest
{
    /// <summary>
    /// An invalid domain must give <c>null</c> or <c>false</c>, the <see cref="DomainParser"/> never throws for it
    /// </summary>
    [TestClass]
    public class DomainParserInvalidInputTest
    {
        private static readonly IDomainParser _domainParser = new DomainParser(PublicSuffixListSnapshot.RuleProvider);

        [TestMethod]
        //Empty label
        [DataRow("sub..example.com")]
        [DataRow("example..com")]
        [DataRow(".example.com")]
        [DataRow("..")]
        //No domain at all
        [DataRow(null)]
        [DataRow("")]
        [DataRow(" ")]
        [DataRow("\t")]
        public void Parse_InvalidDomain_ReturnsNull(string domain)
        {
            Assert.IsNull(_domainParser.Parse(domain));
            Assert.IsFalse(_domainParser.IsValidDomain(domain));
            Assert.IsFalse(_domainParser.TryParse(domain, out var domainInfo));
            Assert.IsNull(domainInfo);
        }

        [TestMethod]
        [DataRow("exa mple.com")]
        [DataRow("exa\tmple.com")]
        [DataRow(" example.com")]
        [DataRow("exam!ple.com")]
        [DataRow("ex%20ample.com")]
        [DataRow("exam(ple).com")]
        [DataRow("exa+mple.com")]
        [DataRow("exa,mple.com")]
        [DataRow("*.example.com")]
        [DataRow("//example.com")]
        [DataRow("ftp://example.com")]
        [DataRow("[::1]")]
        [DataRow("::1")]
        //Not a domain, the Uri class would extract a host
        [DataRow("example.com/path")]
        [DataRow("example.com:80")]
        [DataRow("user@example.com")]
        [DataRow("user:password@example.com")]
        [DataRow("example.com?query")]
        [DataRow("example.com#fragment")]
        [DataRow("example.com ")]
        [DataRow("www.example.com\n")]
        [DataRow("exa\u00a0mple.com")]
        //Only one trailing dot is the root, a second one is an empty label
        [DataRow("example.com..")]
        [DataRow("example.com...")]
        [DataRow("example.com.\u3002")]
        [DataRow("https://example.com..")]
        //Empty label with a label separator of IDNA
        [DataRow("\u3002example.com")]
        [DataRow("example\u3002\u3002com")]
        [DataRow("example.\uff0ecom")]
        public void Parse_InvalidCharacter_ReturnsNull(string domain)
        {
            Assert.IsNull(_domainParser.Parse(domain));
            Assert.IsFalse(_domainParser.IsValidDomain(domain));
            Assert.IsFalse(_domainParser.TryParse(domain, out _));
        }

        /// <summary>
        /// Of an url with the scheme http or https the host is used
        /// </summary>
        [TestMethod]
        [DataRow("http://example.com", "example.com", "example.com")]
        [DataRow("https://www.example.co.uk/path", "www.example.co.uk", "example.co.uk")]
        [DataRow("https://user@www.example.co.uk:8443/path?query#fragment", "www.example.co.uk", "example.co.uk")]
        [DataRow("HTTPS://WWW.EXAMPLE.CO.UK./path", "www.example.co.uk", "example.co.uk")]
        [DataRow("https://www.example\u3002co.uk/path", "www.example.co.uk", "example.co.uk")]
        public void Parse_Url_UsesHost(string domain, string expectedFullyQualifiedDomainName, string expectedRegistrableDomain)
        {
            var domainInfo = _domainParser.Parse(domain);

            Assert.IsNotNull(domainInfo);
            Assert.AreEqual(expectedFullyQualifiedDomainName, domainInfo.FullyQualifiedDomainName);
            Assert.AreEqual(expectedRegistrableDomain, domainInfo.RegistrableDomain);

            //An url is not a valid domain
            Assert.IsFalse(_domainParser.IsValidDomain(domain));
            Assert.IsFalse(_domainParser.TryParse(domain, out var tryParseDomainInfo));
            Assert.IsNull(tryParseDomainInfo);
        }

        /// <summary>
        /// A domain is not checked with the host name rules of the Uri class (position of an underscore or hyphen)
        /// </summary>
        [TestMethod]
        [DataRow("mail.dkim1._domainkey.example.com", "example.com")]
        [DataRow("abc.def._ghi.example.co.uk", "example.co.uk")]
        [DataRow("double.sub.-example.com", "-example.com")]
        public void TryParse_DomainThatTheUriClassRejects_AgreesWithParse(string domain, string expectedRegistrableDomain)
        {
            Assert.AreEqual(expectedRegistrableDomain, _domainParser.Parse(domain)?.RegistrableDomain);
            Assert.IsTrue(_domainParser.IsValidDomain(domain));
            Assert.IsTrue(_domainParser.TryParse(domain, out var domainInfo));
            Assert.AreEqual(domain, domainInfo.FullyQualifiedDomainName);
            Assert.AreEqual(expectedRegistrableDomain, domainInfo.RegistrableDomain);
        }

        [TestMethod]
        public void TryParse_UpperCaseSharpS_AgreesWithParse()
        {
            //The Uri class converts the upper case sharp s (U+1E9E) to the lower case sharp s
            const string domain = "FA\u1e9e.de";

            var domainInfo = _domainParser.Parse(domain);

            Assert.IsNotNull(domainInfo);
            Assert.AreEqual("fa\u00df.de", domainInfo.RegistrableDomain);
            Assert.IsTrue(_domainParser.IsValidDomain(domain));
            Assert.IsTrue(_domainParser.TryParse(domain, out var tryParseDomainInfo));
            Assert.AreEqual("fa\u00df.de", tryParseDomainInfo.RegistrableDomain);
        }

        /// <summary>
        /// The label separators of IDNA (。 ． ｡) are handled like a full stop
        /// </summary>
        [TestMethod]
        [DataRow("www.example\u3002co.uk", "www.example.co.uk", "example.co.uk", "co.uk")]
        [DataRow("www\uff0eexample\uff61co\u3002uk", "www.example.co.uk", "example.co.uk", "co.uk")]
        [DataRow("example.com\u3002", "example.com", "example.com", "com")]
        [DataRow("EXAMPLE\u3002COM", "example.com", "example.com", "com")]
        [DataRow("xn--55qx5d\u3002cn", "xn--55qx5d.cn", null, "xn--55qx5d.cn")]
        public void Parse_UnicodeLabelSeparator_ReturnsSameResultAsWithFullStop(
            string domain,
            string expectedFullyQualifiedDomainName,
            string expectedRegistrableDomain,
            string expectedTopLevelDomain)
        {
            var domainInfo = _domainParser.Parse(domain);

            Assert.IsNotNull(domainInfo);
            Assert.AreEqual(expectedFullyQualifiedDomainName, domainInfo.FullyQualifiedDomainName);
            Assert.AreEqual(expectedRegistrableDomain, domainInfo.RegistrableDomain);
            Assert.AreEqual(expectedTopLevelDomain, domainInfo.TopLevelDomain);

            var isValid = expectedRegistrableDomain != null;
            Assert.AreEqual(isValid, _domainParser.IsValidDomain(domain));
            Assert.AreEqual(isValid, _domainParser.TryParse(domain, out var tryParseDomainInfo));
            Assert.AreEqual(isValid ? expectedFullyQualifiedDomainName : null, tryParseDomainInfo?.FullyQualifiedDomainName);
        }

        [TestMethod]
        [DataRow("_dmarc.example.com", "example.com")]
        [DataRow("-a.example.co.uk", "example.co.uk")]
        [DataRow("www.食狮.公司.cn", "食狮.公司.cn")]
        public void Parse_UnderscoreHyphenAndUnicode_AreValidInALabel(string domain, string expectedRegistrableDomain)
        {
            var domainInfo = _domainParser.Parse(domain);

            Assert.IsNotNull(domainInfo);
            Assert.AreEqual(domain, domainInfo.FullyQualifiedDomainName);
            Assert.AreEqual(expectedRegistrableDomain, domainInfo.RegistrableDomain);
        }

        [TestMethod]
        [DataRow("xn--zz.com")]
        [DataRow("xn--.com")]
        [DataRow("www.xn--zz.co.uk")]
        public void Parse_InvalidPunycode_ReturnsNull(string domain)
        {
            Assert.IsNull(_domainParser.Parse(domain));
            Assert.IsFalse(_domainParser.IsValidDomain(domain));
            Assert.IsFalse(_domainParser.TryParse(domain, out _));
        }

        /// <summary>
        /// Random inputs built from characters that are critical for the parsing, the seed is fixed so the test is repeatable
        /// </summary>
        [TestMethod]
        public void Parse_RandomInput_NeverThrows()
        {
            var inputs = CreateRandomInputs();
            var failures = new List<string>();

            foreach (var input in inputs)
            {
                try
                {
                    var domainInfo = _domainParser.Parse(input);
                    var isValid = _domainParser.IsValidDomain(input);
                    var success = _domainParser.TryParse(input, out var tryParseDomainInfo);

                    if (isValid != success || success != (tryParseDomainInfo != null))
                    {
                        failures.Add($"{Describe(input)}: IsValidDomain {isValid}, TryParse {success}");
                    }

                    if (success && domainInfo == null)
                    {
                        failures.Add($"{Describe(input)}: TryParse succeeds but Parse returns null");
                    }

                    if (Uri.TryCreate(input, UriKind.RelativeOrAbsolute, out var uri))
                    {
                        _domainParser.Parse(uri);
                    }
                }
                catch (Exception exception)
                {
                    failures.Add($"{Describe(input)}: {exception.GetType().Name} {exception.Message}");
                }
            }

            Assert.IsEmpty(failures, $"{failures.Count} failures, the first are:{Environment.NewLine}{string.Join(Environment.NewLine, failures.GetRange(0, Math.Min(20, failures.Count)))}");
        }

        /// <summary>
        /// No part of an url, no whitespace and no label separator of IDNA ends up in a label,
        /// and the parts of the result fit together
        /// </summary>
        [TestMethod]
        public void Parse_RandomInput_ResultIsConsistent()
        {
            var inputs = CreateRandomInputs();
            var failures = new List<string>();

            var resultCount = 0;

            foreach (var input in inputs)
            {
                var domainInfo = _domainParser.Parse(input);
                if (domainInfo == null)
                {
                    continue;
                }

                resultCount++;

                var fullyQualifiedDomainName = domainInfo.FullyQualifiedDomainName;
                var hasScheme = input.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || input.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

                //The FullyQualifiedDomainName is the canonical form of the input, the mapping of IDNA does not change it a second time
                var canonicalDomainInfo = _domainParser.Parse(fullyQualifiedDomainName);
                if (canonicalDomainInfo?.FullyQualifiedDomainName != fullyQualifiedDomainName || canonicalDomainInfo.RegistrableDomain != domainInfo.RegistrableDomain)
                {
                    failures.Add($"{Describe(input)}: FullyQualifiedDomainName {Describe(fullyQualifiedDomainName)} is not the canonical form, parsing it gives {Describe(canonicalDomainInfo?.FullyQualifiedDomainName ?? "null")}");
                }

                //The canonical form of ASCII is lower case
                if (!hasScheme && fullyQualifiedDomainName.All(x => x < 128) && input.All(x => x < 128))
                {
                    var inputWithoutTrailingDot = input.EndsWith('.') ? input.Substring(0, input.Length - 1) : input;
                    if (fullyQualifiedDomainName != inputWithoutTrailingDot.ToLowerInvariant())
                    {
                        failures.Add($"{Describe(input)}: FullyQualifiedDomainName {Describe(fullyQualifiedDomainName)} is not the input in lower case");
                    }
                }

                foreach (var character in fullyQualifiedDomainName)
                {
                    var isAsciiLabelCharacter = (character >= 'a' && character <= 'z') || (character >= '0' && character <= '9') || character == '-' || character == '_' || character == '.';
                    var isUnicodeLabelCharacter = character > 127 && !char.IsWhiteSpace(character) && !char.IsControl(character) && ReplaceUnicodeLabelSeparators(character.ToString()) != ".";

                    if (!isAsciiLabelCharacter && !isUnicodeLabelCharacter)
                    {
                        failures.Add($"{Describe(input)}: FullyQualifiedDomainName {Describe(fullyQualifiedDomainName)} contains \\u{(int)character:x4}");
                        break;
                    }
                }

                if (domainInfo.RegistrableDomain == null)
                {
                    if (domainInfo.TopLevelDomain != fullyQualifiedDomainName || domainInfo.Domain != null || domainInfo.Subdomain != null)
                    {
                        failures.Add($"{Describe(input)}: without registrable domain the FullyQualifiedDomainName {Describe(fullyQualifiedDomainName)} must be the TopLevelDomain {Describe(domainInfo.TopLevelDomain)}");
                    }
                }
                else
                {
                    var expectedRegistrableDomain = $"{domainInfo.Domain}.{domainInfo.TopLevelDomain}";
                    var expectedFullyQualifiedDomainName = domainInfo.Subdomain == null ? expectedRegistrableDomain : $"{domainInfo.Subdomain}.{expectedRegistrableDomain}";

                    if (domainInfo.RegistrableDomain != expectedRegistrableDomain || fullyQualifiedDomainName != expectedFullyQualifiedDomainName || string.IsNullOrEmpty(domainInfo.Domain))
                    {
                        failures.Add($"{Describe(input)}: FullyQualifiedDomainName {Describe(fullyQualifiedDomainName)}, RegistrableDomain {Describe(domainInfo.RegistrableDomain)}, TopLevelDomain {Describe(domainInfo.TopLevelDomain)} do not fit together");
                    }

                    //Parse and TryParse agree, TryParse only rejects in addition an url and a top level domain that is not part of the list
                    var isPartOfList = domainInfo.TopLevelDomainRule.Name != "*";
                    if (!hasScheme && isPartOfList && !_domainParser.TryParse(input, out _))
                    {
                        failures.Add($"{Describe(input)}: Parse returns {Describe(fullyQualifiedDomainName)} but TryParse fails");
                    }
                }
            }

            Assert.IsGreaterThan(100, resultCount, "The random inputs must contain valid domains");

            Assert.IsEmpty(failures, $"{failures.Count} failures, the first are:{Environment.NewLine}{string.Join(Environment.NewLine, failures.GetRange(0, Math.Min(20, failures.Count)))}");
        }

        private static string ReplaceUnicodeLabelSeparators(string input)
        {
            return input.Replace('\u3002', '.').Replace('\uff0e', '.').Replace('\uff61', '.');
        }

        private static List<string> CreateRandomInputs()
        {
            string[] fragments =
            [
                ".", "..", "-", "_", "*", "!", " ", "\t", "\n", "\0", "%", "%20", "%zz", "/", "\\", ":", "@", "?", "#", "[", "]", "(", ")", "+", "=", "~", "'", "\"",
                "xn--", "xn--zz", "xn--55qx5d", "http://", "https://", "ftp://", "//", "com", "co.uk", "uk", "ck", "www", "kobe.jp", "city", "example", "unlisted",
                "a", "Z", "0", "9", "127.0.0.1", "::1", "256", "0x7f", "é", "ß", "İ", "ı", "食狮", "公司", "\u200d", "\u00ad", "\ud83d\ude00", "\ud83d", "。", "．", "｡", "\u00a0",
                new string('a', 63), new string('a', 64), new string('b', 260)
            ];

            var random = new Random(20261208);
            var inputs = new List<string>();

            for (var i = 0; i < 20000; i++)
            {
                var builder = new StringBuilder();
                var fragmentCount = random.Next(1, 9);
                for (var j = 0; j < fragmentCount; j++)
                {
                    builder.Append(fragments[random.Next(fragments.Length)]);
                }

                inputs.Add(builder.ToString());
            }

            return inputs;
        }

        private static string Describe(string input)
        {
            //Escape control characters and unpaired surrogates, otherwise the failure message is not readable
            var builder = new StringBuilder("\"");
            foreach (var character in input.Length > 120 ? input.Substring(0, 120) : input)
            {
                builder.Append(character < ' ' || character > '~' ? $"\\u{(int)character:x4}" : character.ToString());
            }

            return builder.Append('"').ToString();
        }
    }
}
