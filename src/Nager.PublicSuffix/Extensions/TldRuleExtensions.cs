using System.Collections.Generic;
using System.Linq;
using System.Text;
using Nager.PublicSuffix.Models;

namespace Nager.PublicSuffix.Extensions
{
    /// <summary>
    /// TldRule Extensions
    /// </summary>
    public static class TldRuleExtensions
    {
        /// <summary>
        /// Converts the collection of <see cref="TldRule"/> <paramref name="rules"/> to text.
        /// </summary>
        /// <param name="rules">The collection of <see cref="TldRule"/> rules</param>
        /// <returns></returns>
        public static string UnparseRules(this IEnumerable<TldRule> rules)
        {
            var rulesData = new StringBuilder();
            foreach (var division in rules.GroupBy(rule => rule.Division))
            {
                //The rules of an unknown division have no marker
                rulesData.Append(division.Key switch
                {
                    TldRuleDivision.ICANN => "\n// ===BEGIN ICANN DOMAINS===\n",
                    TldRuleDivision.Private => "\n// ===BEGIN PRIVATE DOMAINS===\n",
                    _ => string.Empty
                });

                foreach (var rule in division)
                {
                    rulesData.Append("\n");

                    if (rule.Type == TldRuleType.WildcardException)
                    {
                        rulesData.Append("!");
                    }
                    rulesData.Append(rule.Name);
                }
            
                rulesData.Append(division.Key switch
                {
                    TldRuleDivision.ICANN => "\n// ===END ICANN DOMAINS===\n",
                    TldRuleDivision.Private => "\n// ===END PRIVATE DOMAINS===\n",
                    _ => string.Empty
                });
            }

            return rulesData.ToString();
        }
    }}