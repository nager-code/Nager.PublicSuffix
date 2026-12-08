using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nager.PublicSuffix.Extensions;
using Nager.PublicSuffix.Models;
using Nager.PublicSuffix.RuleParsers;
using System.Linq;

namespace Nager.PublicSuffix.UnitTest
{
    [TestClass]
    public class TldRuleExtensionsTest
    {
        [TestMethod]
        public void UnparseWithExceptionTest()
        {
            const string rulesInText = """
                                   foo.com
                                   !bar.com
                                   !foo.bar.com
                                   """;

            var (rules1, rules2) = ParseUnparseRules(rulesInText);

            CollectionAssert.AreEqual(rules1, rules2);
            Assert.AreEqual(TldRuleType.WildcardException, rules2[1].Type);
        }

        [TestMethod]
        public void UnparseWithWildCardTest()
        {
            const string rulesInText = """
                                   natal.br
                                   net.br
                                   niteroi.br
                                   *.nom.br
                                   not.br
                                   ntr.br
                                   odo.br
                                   ong.br
                                   org.br
                                   """;
            var (rules1, rules2) = ParseUnparseRules(rulesInText);

            CollectionAssert.AreEqual(rules1, rules2);
            Assert.AreEqual(TldRuleType.Wildcard, rules2[3].Type);
        }

        [TestMethod]
        public void UnparseWithDivisionsTest()
        {
            const string rulesInText = """
                                   com
                                   // ===BEGIN ICANN DOMAINS===
                                   uk
                                   co.uk
                                   // ===END ICANN DOMAINS===
                                   // ===BEGIN PRIVATE DOMAINS===
                                   blogspot.com
                                   *.compute.amazonaws.com
                                   // ===END PRIVATE DOMAINS===
                                   """;

            var (rules1, rules2) = ParseUnparseRules(rulesInText);

            CollectionAssert.AreEqual(rules1, rules2);

            var expectedDivisions = new[] { TldRuleDivision.Unknown, TldRuleDivision.ICANN, TldRuleDivision.ICANN, TldRuleDivision.Private, TldRuleDivision.Private };
            CollectionAssert.AreEqual(expectedDivisions, rules1.Select(rule => rule.Division).ToArray());
            CollectionAssert.AreEqual(expectedDivisions, rules2.Select(rule => rule.Division).ToArray());
        }

        [TestMethod]
        public void UnparseWithDivisions_DivisionFilterIsApplicable()
        {
            const string rulesInText = """
                                   // ===BEGIN ICANN DOMAINS===
                                   uk
                                   co.uk
                                   // ===END ICANN DOMAINS===
                                   // ===BEGIN PRIVATE DOMAINS===
                                   blogspot.com
                                   // ===END PRIVATE DOMAINS===
                                   """;

            var rules = new TldRuleParser(TldRuleDivisionFilter.All).ParseRules(rulesInText);
            var rulesUnParsedText = rules.UnparseRules();

            var icannRules = new TldRuleParser(TldRuleDivisionFilter.ICANNOnly).ParseRules(rulesUnParsedText);
            var privateRules = new TldRuleParser(TldRuleDivisionFilter.PrivateOnly).ParseRules(rulesUnParsedText);

            CollectionAssert.AreEqual(new[] { "uk", "co.uk" }, icannRules.Select(rule => rule.Name).ToArray());
            CollectionAssert.AreEqual(new[] { "blogspot.com" }, privateRules.Select(rule => rule.Name).ToArray());
        }

        private static (TldRule[] rules1, TldRule[] rules2) ParseUnparseRules(string rulesText)
        {
            var ruleParser = new TldRuleParser(TldRuleDivisionFilter.All);

            var rules1 = ruleParser.ParseRules(rulesText).ToArray();
            var rulesUnParsedText = rules1.UnparseRules();
            var rules2 = ruleParser.ParseRules(rulesUnParsedText).ToArray();

            return (rules1, rules2);
        }
    }
}
