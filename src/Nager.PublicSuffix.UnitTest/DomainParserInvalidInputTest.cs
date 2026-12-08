using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nager.PublicSuffix.DomainNormalizers;
using Nager.PublicSuffix.UnitTest.Helpers;
using System;
using System.Collections.Generic;
using System.Text;

namespace Nager.PublicSuffix.UnitTest
{
    /// <summary>
    /// An invalid domain must give <c>null</c> or <c>false</c>, the <see cref="DomainParser"/> never throws for it
    /// </summary>
    [TestClass]
    public class DomainParserInvalidInputTest
    {
        private static IEnumerable<(string name, IDomainParser domainParser)> CreateDomainParsers()
        {
            yield return (nameof(UriDomainNormalizer), new DomainParser(PublicSuffixListSnapshot.RuleProvider, new UriDomainNormalizer()));
            yield return (nameof(IdnMappingDomainNormalizer), new DomainParser(PublicSuffixListSnapshot.RuleProvider, new IdnMappingDomainNormalizer()));
        }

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
            foreach (var (name, domainParser) in CreateDomainParsers())
            {
                Assert.IsNull(domainParser.Parse(domain), name);
                Assert.IsFalse(domainParser.IsValidDomain(domain), name);
                Assert.IsFalse(domainParser.TryParse(domain, out var domainInfo), name);
                Assert.IsNull(domainInfo, name);
            }
        }

        [TestMethod]
        [DataRow("exa mple.com")]
        [DataRow("exam!ple.com")]
        [DataRow("ex%20ample.com")]
        [DataRow("*.example.com")]
        public void Parse_InvalidCharacterWithUriNormalization_ReturnsNull(string domain)
        {
            var domainParser = new DomainParser(PublicSuffixListSnapshot.RuleProvider, new UriDomainNormalizer());

            Assert.IsNull(domainParser.Parse(domain));
            Assert.IsFalse(domainParser.IsValidDomain(domain));
        }

        [TestMethod]
        [DataRow("xn--zz.com")]
        [DataRow("xn--.com")]
        [DataRow("www.xn--zz.co.uk")]
        public void Parse_InvalidPunycodeWithIdnMappingNormalization_ReturnsNull(string domain)
        {
            var domainParser = new DomainParser(PublicSuffixListSnapshot.RuleProvider, new IdnMappingDomainNormalizer());

            Assert.IsNull(domainParser.Parse(domain));
            Assert.IsFalse(domainParser.IsValidDomain(domain));
            Assert.IsFalse(domainParser.TryParse(domain, out _));
        }

        /// <summary>
        /// Random inputs built from characters that are critical for the parsing, the seed is fixed so the test is repeatable
        /// </summary>
        [TestMethod]
        public void Parse_RandomInput_NeverThrows()
        {
            string[] fragments =
            [
                ".", "..", "-", "_", "*", "!", " ", "\t", "\n", "\0", "%", "%20", "%zz", "/", "\\", ":", "@", "?", "#", "[", "]", "(", ")", "+", "=", "~", "'", "\"",
                "xn--", "xn--zz", "xn--55qx5d", "http://", "https://", "ftp://", "//", "com", "co.uk", "uk", "ck", "www", "kobe.jp", "city", "example", "unlisted",
                "a", "Z", "0", "9", "127.0.0.1", "::1", "256", "0x7f", "é", "ß", "İ", "ı", "食狮", "公司", "\u200d", "\u00ad", "\ud83d\ude00", "\ud83d", "。", "．",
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

            var failures = new List<string>();

            foreach (var (name, domainParser) in CreateDomainParsers())
            {
                foreach (var input in inputs)
                {
                    try
                    {
                        var domainInfo = domainParser.Parse(input);
                        var isValid = domainParser.IsValidDomain(input);
                        var success = domainParser.TryParse(input, out var tryParseDomainInfo);

                        if (isValid != success || success != (tryParseDomainInfo != null))
                        {
                            failures.Add($"{name} {Describe(input)}: IsValidDomain {isValid}, TryParse {success}");
                        }

                        if (success && domainInfo == null)
                        {
                            failures.Add($"{name} {Describe(input)}: TryParse succeeds but Parse returns null");
                        }

                        if (Uri.TryCreate(input, UriKind.RelativeOrAbsolute, out var uri))
                        {
                            domainParser.Parse(uri);
                        }
                    }
                    catch (Exception exception)
                    {
                        failures.Add($"{name} {Describe(input)}: {exception.GetType().Name} {exception.Message}");
                    }
                }
            }

            Assert.IsEmpty(failures, $"{failures.Count} failures, the first are:{Environment.NewLine}{string.Join(Environment.NewLine, failures.GetRange(0, Math.Min(20, failures.Count)))}");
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
