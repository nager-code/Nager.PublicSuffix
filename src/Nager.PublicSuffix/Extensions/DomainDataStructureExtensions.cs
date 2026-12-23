using Nager.PublicSuffix.Models;
using System.Collections.Generic;

namespace Nager.PublicSuffix.Extensions
{
    /// <summary>
    /// <see cref="DomainDataStructure"/> extension methods to create the TLD Tree.
    /// </summary>
    public static class DomainDataStructureExtensions
    {
        /// <summary>
        /// Add all the rules in <paramref name="tldRules"/> to <paramref name="structure"/>.
        /// </summary>
        /// <param name="structure">The structure to appened the rule.</param>
        /// <param name="tldRules">The rules to append.</param>
        public static void AddRules(
            this DomainDataStructure structure,
            IEnumerable<TldRule> tldRules)
        {
            foreach (var tldRule in tldRules)
            {
                structure.AddRule(tldRule);
            }
        }

        /// <summary>
        /// Add <paramref name="tldRule"/> to <paramref name="structure"/>.
        /// </summary>
        /// <param name="structure">The structure to append the rule.</param>
        /// <param name="tldRule">The rule to append.</param>
        public static void AddRule(
            this DomainDataStructure structure,
            TldRule tldRule)
        {
            //Walk the labels from right to left without splitting the name
            var name = tldRule.Name;
            var end = name.Length;

            while (true)
            {
                var separatorIndex = end > 0 ? name.LastIndexOf('.', end - 1) : -1;
                var labelStart = separatorIndex + 1;

                structure = structure.GetOrAddNested(name, labelStart, end - labelStart);

                if (separatorIndex < 0)
                {
                    structure.TldRule = tldRule;
                    return;
                }

                end = separatorIndex;
            }
        }

        /// <summary>
        /// Get collection of <see cref="TldRule"/> rules from <paramref name="structure"/>.
        /// </summary>
        /// <param name="structure">The <see cref="DomainDataStructure"/> structure from which to obtain the rules</param>
        /// <returns></returns>
        public static IEnumerable<TldRule> GetRules(this DomainDataStructure structure)
        {
            foreach (var dataStructure in structure.NestedValues)
            {
                if (dataStructure.TldRule is not null)
                {
                    yield return dataStructure.TldRule;
                }

                foreach (var tldRule in dataStructure.GetRules())
                {
                    yield return tldRule;
                }
            }
        }
    }
}
