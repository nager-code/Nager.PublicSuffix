using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nager.PublicSuffix.Models;
using Nager.PublicSuffix.RuleParsers;
using System.Linq;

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
    }
}
