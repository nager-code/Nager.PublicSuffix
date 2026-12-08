using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nager.PublicSuffix.Models;
using Nager.PublicSuffix.RuleParsers;
using Nager.PublicSuffix.UnitTest.Helpers;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Nager.PublicSuffix.UnitTest
{
    [TestClass]
    public class TldRuleParserTest
    {
        private static readonly string[] LinesWithDivisions =
        [
            "example.above",
            "// ===BEGIN ICANN DOMAINS===",
            "uk", "co.uk",
            "// ===END ICANN DOMAINS===",
            "example.between",
            "// ===BEGIN PRIVATE DOMAINS===",
            "blogspot.com", "no-ip.co.uk",
            "// ===END PRIVATE DOMAINS===",
            "example.after"
        ];

        [TestMethod]
        public void ParseRules_Lines_ReturnsRulesInOrder()
        {
            var lines = new string[] { "com", "uk", "co.uk" };

            var ruleParser = new TldRuleParser(TldRuleDivisionFilter.All);
            var tldRules = ruleParser.ParseRules(lines).ToList();

            CollectionAssert.AreEqual(new[] { "com", "uk", "co.uk" }, tldRules.Select(tldRule => tldRule.Name).ToArray());
        }

        [TestMethod]
        public void ParseRules_CommentsAndEmptyLines_AreIgnored()
        {
            var lines = new string[] { "com", "//this is a example comment", "", "// uk : https://example.com", "uk", "co.uk" };

            var ruleParser = new TldRuleParser(TldRuleDivisionFilter.All);
            var tldRules = ruleParser.ParseRules(lines).ToList();

            CollectionAssert.AreEqual(new[] { "com", "uk", "co.uk" }, tldRules.Select(tldRule => tldRule.Name).ToArray());
        }

        [TestMethod]
        [DataRow("com\nuk\nco.uk\n\n// comment\n*.ck\n!www.ck\n")]
        [DataRow("com\r\nuk\r\nco.uk\r\n\r\n// comment\r\n*.ck\r\n!www.ck\r\n")]
        public void ParseRules_Text_SupportsUnixAndWindowsLineEndings(string data)
        {
            var ruleParser = new TldRuleParser(TldRuleDivisionFilter.All);
            var tldRules = ruleParser.ParseRules(data).ToList();

            CollectionAssert.AreEqual(new[] { "com", "uk", "co.uk", "*.ck", "www.ck" }, tldRules.Select(tldRule => tldRule.Name).ToArray());
            CollectionAssert.AreEqual(
                new[] { TldRuleType.Normal, TldRuleType.Normal, TldRuleType.Normal, TldRuleType.Wildcard, TldRuleType.WildcardException },
                tldRules.Select(tldRule => tldRule.Type).ToArray());
        }

        /// <summary>
        /// Format specification: "Each line is only read up to the first whitespace"
        /// </summary>
        [TestMethod]
        [DataRow("com // comment", "com", TldRuleType.Normal)]
        [DataRow("co.uk\tcomment", "co.uk", TldRuleType.Normal)]
        [DataRow("co.uk and.more.text", "co.uk", TldRuleType.Normal)]
        [DataRow("*.ck // wildcard", "*.ck", TldRuleType.Wildcard)]
        [DataRow("!www.ck // exception", "www.ck", TldRuleType.WildcardException)]
        [DataRow("  com  // indented", "com", TldRuleType.Normal)]
        public async Task ParseRules_Line_IsOnlyReadUpToFirstWhitespace(string line, string expectedName, TldRuleType expectedType)
        {
            var ruleParser = new TldRuleParser(TldRuleDivisionFilter.All);

            var rulesOfLines = ruleParser.ParseRules(new[] { line }).ToList();
            var rulesOfText = ruleParser.ParseRules($"{line}\nnet").ToList();

            var rulesOfReader = new List<TldRule>();
            using var reader = new StringReader($"{line}\nnet");
            await ruleParser.ParseRulesAsync(reader, rulesOfReader.Add);

            Assert.HasCount(1, rulesOfLines);
            Assert.AreEqual(expectedName, rulesOfLines[0].Name);
            Assert.AreEqual(expectedType, rulesOfLines[0].Type);

            CollectionAssert.AreEqual(new[] { expectedName, "net" }, rulesOfText.Select(tldRule => tldRule.Name).ToArray());
            CollectionAssert.AreEqual(new[] { expectedName, "net" }, rulesOfReader.Select(tldRule => tldRule.Name).ToArray());
        }

        [TestMethod]
        [DataRow("bar.*.foo")]
        [DataRow("*.*.foo")]
        public async Task ParseRules_WildcardNotLeftMost_ThrowsFormatException(string line)
        {
            var ruleParser = new TldRuleParser(TldRuleDivisionFilter.All);

            Assert.ThrowsExactly<FormatException>(() => ruleParser.ParseRules(new[] { "com", line }).ToList());

            using var reader = new StringReader($"com\n{line}\n");
            await Assert.ThrowsExactlyAsync<FormatException>(() => ruleParser.ParseRulesAsync(reader, _ => { }));
        }

        [TestMethod]
        public void ParseRules_RuleWithTrailingWhitespace_IsTrimmed()
        {
            var lines = new string[] { "com ", "co.uk\t" };

            var ruleParser = new TldRuleParser(TldRuleDivisionFilter.All);
            var tldRules = ruleParser.ParseRules(lines).ToList();

            CollectionAssert.AreEqual(new[] { "com", "co.uk" }, tldRules.Select(tldRule => tldRule.Name).ToArray());
        }

        [TestMethod]
        public void ParseRules_DivisionMarkers_SetDivisionOfRules()
        {
            var ruleParser = new TldRuleParser(TldRuleDivisionFilter.All);
            var tldRules = ruleParser.ParseRules(LinesWithDivisions).ToList();

            Assert.HasCount(7, tldRules);

            Assert.AreEqual("example.above", tldRules[0].Name);
            Assert.AreEqual(TldRuleDivision.Unknown, tldRules[0].Division);

            Assert.AreEqual("uk", tldRules[1].Name);
            Assert.AreEqual(TldRuleDivision.ICANN, tldRules[1].Division);
            Assert.AreEqual("co.uk", tldRules[2].Name);
            Assert.AreEqual(TldRuleDivision.ICANN, tldRules[2].Division);

            Assert.AreEqual("example.between", tldRules[3].Name);
            Assert.AreEqual(TldRuleDivision.Unknown, tldRules[3].Division);

            Assert.AreEqual("blogspot.com", tldRules[4].Name);
            Assert.AreEqual(TldRuleDivision.Private, tldRules[4].Division);
            Assert.AreEqual("no-ip.co.uk", tldRules[5].Name);
            Assert.AreEqual(TldRuleDivision.Private, tldRules[5].Division);

            Assert.AreEqual("example.after", tldRules[6].Name);
            Assert.AreEqual(TldRuleDivision.Unknown, tldRules[6].Division);
        }

        [TestMethod]
        [DataRow(TldRuleDivisionFilter.All, new[] { "example.above", "uk", "co.uk", "example.between", "blogspot.com", "no-ip.co.uk", "example.after" })]
        [DataRow(TldRuleDivisionFilter.ICANNOnly, new[] { "example.above", "uk", "co.uk", "example.between", "example.after" })]
        [DataRow(TldRuleDivisionFilter.PrivateOnly, new[] { "example.above", "example.between", "blogspot.com", "no-ip.co.uk", "example.after" })]
        public void ParseRules_DivisionFilter_SkipsRulesOfOtherDivision(TldRuleDivisionFilter tldRuleDivisionFilter, string[] expectedRuleNames)
        {
            var ruleParser = new TldRuleParser(tldRuleDivisionFilter);
            var tldRules = ruleParser.ParseRules(LinesWithDivisions).ToList();

            CollectionAssert.AreEqual(expectedRuleNames, tldRules.Select(tldRule => tldRule.Name).ToArray());
        }

        [TestMethod]
        public void ParseRules_WhitespaceLinesAndIndentedComments_AreIgnored()
        {
            var data = "com\r\n\r\n   \r\n  // indented comment\n\tuk \rco.uk";

            var ruleParser = new TldRuleParser(TldRuleDivisionFilter.All);
            var tldRules = ruleParser.ParseRules(data).ToList();

            CollectionAssert.AreEqual(new[] { "com", "uk", "co.uk" }, tldRules.Select(tldRule => tldRule.Name).ToArray());
        }

        [TestMethod]
        [DataRow(1)]
        [DataRow(3)]
        [DataRow(4096)]
        public async Task ParseRulesAsync_ChunkedData_ReturnsSameRulesAsParseRules(int chunkSize)
        {
            var data = string.Join("\r\n", LinesWithDivisions) + "\r\n\r\n*.ck\r\n!www.ck";

            foreach (var tldRuleDivisionFilter in new[] { TldRuleDivisionFilter.All, TldRuleDivisionFilter.ICANNOnly, TldRuleDivisionFilter.PrivateOnly })
            {
                var ruleParser = new TldRuleParser(tldRuleDivisionFilter);
                var expectedRules = ruleParser.ParseRules(data).ToList();

                var tldRules = new List<TldRule>();
                using var reader = new ChunkedStringReader(data, chunkSize);
                var ruleCount = await ruleParser.ParseRulesAsync(reader, tldRules.Add);

                Assert.AreEqual(expectedRules.Count, ruleCount);
                AssertRulesAreEqual(expectedRules, tldRules);
            }
        }

        [TestMethod]
        [DataRow(7)]
        [DataRow(4096)]
        [DataRow(100000)]
        public async Task ParseRulesAsync_BundledSnapshot_ReturnsSameRulesAsParseRules(int chunkSize)
        {
            var data = File.ReadAllText(PublicSuffixListSnapshot.FilePath);

            var ruleParser = new TldRuleParser(TldRuleDivisionFilter.All);

            var tldRules = new List<TldRule>();
            using var reader = new ChunkedStringReader(data, chunkSize);
            var ruleCount = await ruleParser.ParseRulesAsync(reader, tldRules.Add);

            Assert.AreEqual(PublicSuffixListSnapshot.Rules.Count, ruleCount);
            AssertRulesAreEqual(PublicSuffixListSnapshot.Rules, tldRules);
        }

        [TestMethod]
        public async Task ParseRulesAsync_LineLongerThanBuffer_IsParsed()
        {
            var longComment = "// " + new string('x', 20000);
            var longRule = new string('a', 10000) + ".com";
            var data = $"com\n{longComment}\n{longRule}\nuk";

            var ruleParser = new TldRuleParser(TldRuleDivisionFilter.All);

            var tldRules = new List<TldRule>();
            using var reader = new StringReader(data);
            var ruleCount = await ruleParser.ParseRulesAsync(reader, tldRules.Add);

            Assert.AreEqual(3, ruleCount);
            CollectionAssert.AreEqual(new[] { "com", longRule, "uk" }, tldRules.Select(tldRule => tldRule.Name).ToArray());
        }

        [TestMethod]
        public async Task ParseRulesAsync_EmptyData_ReturnsNoRules()
        {
            var ruleParser = new TldRuleParser(TldRuleDivisionFilter.All);

            var tldRules = new List<TldRule>();
            using var reader = new StringReader(string.Empty);
            var ruleCount = await ruleParser.ParseRulesAsync(reader, tldRules.Add);

            Assert.AreEqual(0, ruleCount);
            Assert.IsEmpty(tldRules);
        }

        [TestMethod]
        public async Task ParseRulesAsync_Canceled_ThrowsOperationCanceledException()
        {
            var ruleParser = new TldRuleParser(TldRuleDivisionFilter.All);

            using var cancellationTokenSource = new CancellationTokenSource();
            cancellationTokenSource.Cancel();

            using var reader = new ChunkedStringReader("com\nuk", 1);
            await Assert.ThrowsAsync<OperationCanceledException>(
                () => ruleParser.ParseRulesAsync(reader, _ => { }, cancellationTokenSource.Token));
        }

        private static void AssertRulesAreEqual(IReadOnlyList<TldRule> expectedRules, IReadOnlyList<TldRule> tldRules)
        {
            Assert.HasCount(expectedRules.Count, tldRules);

            for (var i = 0; i < expectedRules.Count; i++)
            {
                Assert.AreEqual(expectedRules[i].Name, tldRules[i].Name);
                Assert.AreEqual(expectedRules[i].Type, tldRules[i].Type);
                Assert.AreEqual(expectedRules[i].LabelCount, tldRules[i].LabelCount);
                Assert.AreEqual(expectedRules[i].Division, tldRules[i].Division);
            }
        }
    }
}
