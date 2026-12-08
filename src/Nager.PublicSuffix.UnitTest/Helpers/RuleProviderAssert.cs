using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nager.PublicSuffix.Models;
using Nager.PublicSuffix.RuleProviders;
using System.Collections.Generic;
using System.Linq;

namespace Nager.PublicSuffix.UnitTest.Helpers
{
    internal static class RuleProviderAssert
    {
        /// <summary>
        /// Both rule providers must contain exactly the same rules
        /// </summary>
        public static void HasSameRules(IRuleProvider expected, IRuleProvider actual)
        {
            var expectedRules = GetRules(expected);
            var actualRules = GetRules(actual);

            Assert.IsNotEmpty(expectedRules);
            CollectionAssert.AreEqual(expectedRules, actualRules);
        }

        private static List<string> GetRules(IRuleProvider ruleProvider)
        {
            var domainDataStructure = ruleProvider.GetDomainDataStructure();
            Assert.IsNotNull(domainDataStructure);

            var rules = new List<string>();
            Collect(domainDataStructure, rules);
            rules.Sort(string.CompareOrdinal);

            return rules;
        }

        private static void Collect(DomainDataStructure domainDataStructure, List<string> rules)
        {
            if (domainDataStructure.TldRule != null)
            {
                rules.Add($"{domainDataStructure.TldRule.Type} {domainDataStructure.TldRule.Name} {domainDataStructure.TldRule.Division}");
            }

            foreach (var nested in domainDataStructure.Nested.Values.ToList())
            {
                Collect(nested, rules);
            }
        }
    }
}
