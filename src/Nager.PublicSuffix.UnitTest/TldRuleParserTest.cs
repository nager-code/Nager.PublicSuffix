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
        [TestMethod]
        public void ParseValidData1()
        {
            var lines = new string[] { "com", "uk", "co.uk" };

            var ruleParser = new TldRuleParser(TldRuleDivisionFilter.All);
            var tldRules = ruleParser.ParseRules(lines).ToList();

            Assert.AreEqual("com", tldRules[0].Name);
            Assert.AreEqual("uk", tldRules[1].Name);
            Assert.AreEqual("co.uk", tldRules[2].Name);
        }

        [TestMethod]
        public void ParseValidData2()
        {
            var lines = new string[] { "com", "//this is a example comment", "uk", "co.uk" };

            var ruleParser = new TldRuleParser(TldRuleDivisionFilter.All);
            var tldRules = ruleParser.ParseRules(lines).ToList();

            Assert.AreEqual("com", tldRules[0].Name);
            Assert.AreEqual("uk", tldRules[1].Name);
            Assert.AreEqual("co.uk", tldRules[2].Name);
        }

        [TestMethod]
        public void ParseValidData3()
        {
            var lines = new string[] 
            {
                "example.above",
                "// ===BEGIN ICANN DOMAINS===",
                "uk", "co.uk",
                "// ===END ICANN DOMAINS===",
                "example.between",
                "// ===BEGIN PRIVATE DOMAINS===",
                "blogspot.com","no-ip.co.uk",
                "// ===END PRIVATE DOMAINS===",
                "example.after"
            };

            var ruleParser = new TldRuleParser(TldRuleDivisionFilter.All);
            var tldRules = ruleParser.ParseRules(lines).ToList();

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
        public void ParseValidDataWithWhitespaceAndMixedNewlines()
        {
            var data = "com\r\n\r\n   \r\n  // indented comment\n\tuk \rco.uk";

            var ruleParser = new TldRuleParser(TldRuleDivisionFilter.All);
            var tldRules = ruleParser.ParseRules(data).ToList();

            Assert.HasCount(3, tldRules);
            Assert.AreEqual("com", tldRules[0].Name);
            Assert.AreEqual("uk", tldRules[1].Name);
            Assert.AreEqual("co.uk", tldRules[2].Name);
        }

        [TestMethod]
        [DataRow(1)]
        [DataRow(3)]
        [DataRow(4096)]
        public async Task ParseRulesAsync_ChunkedData_SameRulesAsStringParser(int chunkSize)
        {
            var data = string.Join("\r\n",
                "example.above",
                "// ===BEGIN ICANN DOMAINS===",
                "uk", "co.uk", "", "*.ck", "!www.ck",
                "// ===END ICANN DOMAINS===",
                "example.between",
                "// ===BEGIN PRIVATE DOMAINS===",
                "blogspot.com", "no-ip.co.uk",
                "// ===END PRIVATE DOMAINS===",
                "example.after");

            foreach (var filter in new[] { TldRuleDivisionFilter.All, TldRuleDivisionFilter.ICANNOnly, TldRuleDivisionFilter.PrivateOnly })
            {
                var ruleParser = new TldRuleParser(filter);
                var expectedRules = ruleParser.ParseRules(data).ToList();

                var tldRules = new List<TldRule>();
                using var reader = new ChunkedStringReader(data, chunkSize);
                var ruleCount = await ruleParser.ParseRulesAsync(reader, tldRules.Add, TestContext.CancellationToken);

                Assert.AreEqual(expectedRules.Count, ruleCount);
                AssertRulesAreEqual(expectedRules, tldRules);
            }
        }

        [TestMethod]
        [DataRow(7)]
        [DataRow(4096)]
        [DataRow(100000)]
        public async Task ParseRulesAsync_PublicSuffixList_SameRulesAsStringParser(int chunkSize)
        {
            var data = await File.ReadAllTextAsync("public_suffix_list.dat", TestContext.CancellationToken);

            var ruleParser = new TldRuleParser(TldRuleDivisionFilter.All);
            var expectedRules = ruleParser.ParseRules(data).ToList();

            var tldRules = new List<TldRule>();
            using var reader = new ChunkedStringReader(data, chunkSize);
            var ruleCount = await ruleParser.ParseRulesAsync(reader, tldRules.Add, TestContext.CancellationToken);

            Assert.IsGreaterThan(9000, ruleCount);
            Assert.AreEqual(expectedRules.Count, ruleCount);
            AssertRulesAreEqual(expectedRules, tldRules);
        }

        [TestMethod]
        public async Task ParseRulesAsync_LineLongerThanBuffer_RulesAreParsed()
        {
            var longComment = "// " + new string('x', 20000);
            var longRule = new string('a', 10000) + ".com";
            var data = $"com\n{longComment}\n{longRule}\nuk";

            var ruleParser = new TldRuleParser(TldRuleDivisionFilter.All);

            var tldRules = new List<TldRule>();
            using var reader = new StringReader(data);
            var ruleCount = await ruleParser.ParseRulesAsync(reader, tldRules.Add, TestContext.CancellationToken);

            Assert.AreEqual(3, ruleCount);
            Assert.AreEqual("com", tldRules[0].Name);
            Assert.AreEqual(longRule, tldRules[1].Name);
            Assert.AreEqual("uk", tldRules[2].Name);
        }

        [TestMethod]
        public async Task ParseRulesAsync_EmptyData_NoRules()
        {
            var ruleParser = new TldRuleParser(TldRuleDivisionFilter.All);

            var tldRules = new List<TldRule>();
            using var reader = new StringReader(string.Empty);
            var ruleCount = await ruleParser.ParseRulesAsync(reader, tldRules.Add, TestContext.CancellationToken);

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

        public TestContext TestContext { get; set; }

        private static void AssertRulesAreEqual(List<TldRule> expectedRules, List<TldRule> tldRules)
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
