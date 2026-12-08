using Nager.PublicSuffix.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Nager.PublicSuffix.UnitTest.Helpers
{
    /// <summary>
    /// A deliberately simple implementation of the algorithm from https://publicsuffix.org/list/<para />
    /// It shares no code with the library (no tree, only set lookups) and is used as oracle to verify
    /// the <see cref="DomainParser"/> against every rule of the Public Suffix List.
    /// </summary>
    /// <remarks>
    /// Only rules with a wildcard in the left-most label are supported, the Public Suffix List contains no other wildcard rules.
    /// </remarks>
    internal sealed class ReferencePublicSuffixAlgorithm
    {
        private readonly HashSet<string> _normalRules = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _wildcardRules = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _exceptionRules = new HashSet<string>(StringComparer.Ordinal);

        public ReferencePublicSuffixAlgorithm(IEnumerable<TldRule> rules)
        {
            foreach (var rule in rules)
            {
                switch (rule.Type)
                {
                    case TldRuleType.Normal:
                        this._normalRules.Add(rule.Name);
                        break;
                    case TldRuleType.Wildcard:
                        if (!rule.Name.StartsWith("*.", StringComparison.Ordinal) || rule.Name.IndexOf('*', 1) != -1)
                        {
                            throw new NotSupportedException($"Only a wildcard in the left-most label is supported: {rule.Name}");
                        }
                        //Stored without the "*." prefix
                        this._wildcardRules.Add(rule.Name.Substring(2));
                        break;
                    case TldRuleType.WildcardException:
                        this._exceptionRules.Add(rule.Name);
                        break;
                }
            }
        }

        /// <summary>
        /// Split a lower case domain without leading or trailing dot into public suffix and registrable domain
        /// </summary>
        /// <param name="domain">The domain in the notation of the rules (unicode, lower case)</param>
        /// <returns>
        /// <c>isListed</c> is false if only the implicit default rule <c>*</c> matches<para />
        /// <c>registrableDomain</c> is null if the domain itself is a public suffix
        /// </returns>
        public (string publicSuffix, string registrableDomain, bool isListed) Evaluate(string domain)
        {
            var labels = domain.Split('.');

            //If no rules match, the prevailing rule is "*"
            var publicSuffixLabelCount = 1;
            var isListed = false;

            for (var i = labels.Length - 1; i >= 0; i--)
            {
                var candidate = string.Join(".", labels.Skip(i));
                var labelCount = labels.Length - i;

                if (this._exceptionRules.Contains(candidate))
                {
                    //An exception rule always prevails, the public suffix is the rule without its left-most label
                    publicSuffixLabelCount = labelCount - 1;
                    isListed = true;
                    break;
                }

                var parent = string.Join(".", labels.Skip(i + 1));
                var isMatch = this._normalRules.Contains(candidate) || (labelCount > 1 && this._wildcardRules.Contains(parent));

                if (isMatch)
                {
                    //Otherwise the rule with the most labels prevails, the loop moves from short to long candidates
                    publicSuffixLabelCount = labelCount;
                    isListed = true;
                }
            }

            var publicSuffix = string.Join(".", labels.Skip(labels.Length - publicSuffixLabelCount));
            var registrableDomain = labels.Length > publicSuffixLabelCount
                ? string.Join(".", labels.Skip(labels.Length - publicSuffixLabelCount - 1))
                : null;

            return (publicSuffix, registrableDomain, isListed);
        }
    }
}
