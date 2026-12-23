using Nager.PublicSuffix.DomainNormalizers;
using Nager.PublicSuffix.Models;
using Nager.PublicSuffix.RuleProviders;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace Nager.PublicSuffix
{
    /// <summary>
    /// Domain Parser
    /// </summary>
    public sealed class DomainParser : IDomainParser
    {
        private readonly IRuleProvider _ruleProvider;
        private readonly IDomainNormalizer _domainNormalizer;
        private readonly bool _hasOwnDomainNormalizer;

        /// <summary>
        /// Creates and initializes a DomainParser
        /// </summary>
        /// <param name="ruleProvider">A rule provider from interface <see cref="IRuleProvider"/>.</param>
        /// <param name="domainNormalizer">
        /// An own <see cref="IDomainNormalizer"/>, without it the <see cref="DomainNormalizer"/> is used.
        /// It is used for every method, <see cref="Parse(Uri)"/> passes the host of the uri to it.
        /// </param>
        /// <exception cref="ArgumentNullException"><paramref name="ruleProvider"/> is null.</exception>
        public DomainParser(
            IRuleProvider ruleProvider,
            IDomainNormalizer? domainNormalizer = default)
        {
            this._ruleProvider = ruleProvider ?? throw new ArgumentNullException(nameof(ruleProvider));
            this._domainNormalizer = domainNormalizer ?? new DomainNormalizer();

            //A derived class can implement the interface again, only the DomainNormalizer itself is handled like the default
            this._hasOwnDomainNormalizer = this._domainNormalizer.GetType() != typeof(DomainNormalizer);
        }

        /// <inheritdoc/>
        public DomainInfo? Parse(Uri fullyQualifiedDomainName)
        {
            // Only an absolute uri has a host
            if (fullyQualifiedDomainName is null || !fullyQualifiedDomainName.IsAbsoluteUri)
            {
                return null;
            }

            // The Uri class changes a host with characters outside of ASCII, the host is read from the uri as it is written
            if (!DomainNormalizerHelper.TryGetHost(fullyQualifiedDomainName, out var host))
            {
                return null;
            }

            // An own domain normalizer decides about the host like about the input of Parse(string)
            if (this._hasOwnDomainNormalizer)
            {
                return this.ParseDomain(host, out _);
            }

            // A trailing dot marks a fully qualified domain name, it is not part of the domain (same handling as for a string)
            // The Uri class splits the host at the label separators of IDNA but keeps them in the host
            var partlyNormalizedDomain = DomainNormalizerHelper.RemoveTrailingDot(DomainNormalizerHelper.ReplaceUnicodeLabelSeparators(host));
            if (partlyNormalizedDomain.Length > DomainNormalizerHelper.MaximumDomainLength)
            {
                return null;
            }

            // The Uri class accepts characters in a host that are not valid in a label, for example a no-break space
            if (!DomainNormalizerHelper.ContainsOnlyLabelCharacters(partlyNormalizedDomain))
            {
                return null;
            }

            // The host is converted to its canonical form with the mapping of IDNA, like the DomainNormalizer converts a domain
            if (!DomainNormalizerHelper.TryMapDomain(partlyNormalizedDomain, out var mappedDomain, out var parts))
            {
                return null;
            }

            return this.GetDomainFromParts(mappedDomain, parts, out _);
        }

        /// <inheritdoc/>
        public DomainInfo? Parse(string fullyQualifiedDomainName)
        {
            return this.ParseDomain(fullyQualifiedDomainName, out _);
        }

        /// <summary>
        /// Parses the domain like <see cref="Parse(string)"/>
        /// </summary>
        /// <param name="fullyQualifiedDomainName">The domain</param>
        /// <param name="isDefaultRule">True if only the implicit rule <c>*</c> matches, the top level domain is not part of the list</param>
        private DomainInfo? ParseDomain(
            string fullyQualifiedDomainName,
            out bool isDefaultRule)
        {
            isDefaultRule = false;

            // A leading dot is an empty label, such a domain has no registrable domain
            if (!string.IsNullOrEmpty(fullyQualifiedDomainName) && DomainNormalizerHelper.IsLabelSeparator(fullyQualifiedDomainName[0]))
            {
                return null;
            }

            if (!this._domainNormalizer.TryNormalize(fullyQualifiedDomainName, out var normalizedDomain, out var labels))
            {
                return null;
            }

            // An own domain normalizer can return true without a result
            if (normalizedDomain is null || labels is null)
            {
                return null;
            }

            return this.GetDomainFromParts(normalizedDomain, labels, out isDefaultRule);
        }

        /// <inheritdoc/>
        public bool IsValidDomain(string fullyQualifiedDomainName)
        {
            return this.TryParse(fullyQualifiedDomainName, out _);
        }

        /// <inheritdoc/>
        public bool TryParse(
            string fullyQualifiedDomainName,
            [NotNullWhen(true)] out DomainInfo? domainInfo)
        {
            domainInfo = null;

            if (string.IsNullOrEmpty(fullyQualifiedDomainName))
            {
                return false;
            }

            // A domain with a trailing dot has at most one character more than the maximum length
            if (fullyQualifiedDomainName.Length > DomainNormalizerHelper.MaximumDomainLength + 1)
            {
                return false;
            }

            // Only a domain is valid, an url is not a domain even if the domain normalizer accepts it.
            // Everything else decides the domain normalizer, so TryParse and Parse always agree
            if (!DomainNormalizerHelper.ContainsOnlyLabelCharacters(DomainNormalizerHelper.ReplaceUnicodeLabelSeparators(fullyQualifiedDomainName)))
            {
                return false;
            }

            // The rule provider can load new rules at any time, the rules of the parsed domain decide whether its top level domain is part of the list
            var parsedDomainInfo = this.ParseDomain(fullyQualifiedDomainName, out var isDefaultRule);
            if (parsedDomainInfo is null)
            {
                return false;
            }

            // Only the implicit rule "*" matches, the top level domain is not part of the list
            if (isDefaultRule)
            {
                return false;
            }

            if (string.IsNullOrEmpty(parsedDomainInfo.Domain))
            {
                return false;
            }

            domainInfo = parsedDomainInfo;
            return true;
        }

        /// <summary>
        /// Finds the prevailing rule for the labels and creates the <see cref="DomainInfo"/>
        /// </summary>
        /// <param name="domain">The domain in its canonical form</param>
        /// <param name="parts">The labels of the domain in reverse order, the list is not changed (it can belong to an own domain normalizer)</param>
        /// <param name="isDefaultRule">True if only the implicit rule <c>*</c> matches</param>
        private DomainInfo? GetDomainFromParts(
            string? domain,
            List<string> parts,
            out bool isDefaultRule)
        {
            isDefaultRule = false;

            if (domain is null)
            {
                return null;
            }

            // An empty label is not allowed, for example "sub..example.com"
            if (parts is null || parts.Count == 0 || ContainsEmptyLabel(parts))
            {
                return null;
            }

            var domainDataStructure = this._ruleProvider.GetDomainDataStructure();
            if (domainDataStructure is null)
            {
                throw new InvalidOperationException("The rules are not loaded, call BuildAsync of the rule provider first");
            }

            if (domainDataStructure.TldRule is null)
            {
                throw new InvalidOperationException("The DomainDataStructure of the rule provider has no rule at its root, the root requires the rule *");
            }

            var winningRule = FindWinningRule(parts, 0, domainDataStructure, null);
            if (winningRule is null)
            {
                return null;
            }

            // The root of the same tree decides, a later call of the rule provider can return a tree with new rules
            var winningRuleIsDefaultRule = ReferenceEquals(winningRule, domainDataStructure.TldRule);

            // Domain is TLD, the domain info contains the domain as top level domain but no registrable domain.
            // The rule is stored at the node of its labels, the domain is its public suffix and the names do not have to be compared.
            if (parts.Count == winningRule.LabelCount)
            {
                // A single label that is not part of the list (localhost) is not a domain
                if (winningRuleIsDefaultRule)
                {
                    return null;
                }

                return new DomainInfo(domain, winningRule);
            }

            // No rule of the list matches, the implicit rule "*" prevails and the last label is the public suffix
            if (winningRuleIsDefaultRule && IsIpAddress(domain))
            {
                return null;
            }

            isDefaultRule = winningRuleIsDefaultRule;
            return new DomainInfo(domain, winningRule);
        }

        private static bool IsIpAddress(string domain)
        {
            var hostNameType = Uri.CheckHostName(domain);

            return hostNameType == UriHostNameType.IPv4 || hostNameType == UriHostNameType.IPv6;
        }

        private static bool ContainsEmptyLabel(List<string> parts)
        {
            for (var i = 0; i < parts.Count; i++)
            {
                if (parts[i].Length == 0)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Finds the prevailing rule of all rules that match the labels
        /// </summary>
        /// <remarks>
        /// The rules are compared while the tree is traversed, no list of the matching rules is created and sorted.
        /// </remarks>
        /// <param name="parts">The labels of the domain in reverse order</param>
        /// <param name="index">The index of the label that belongs to the children of <paramref name="domainDataStructure"/></param>
        /// <param name="domainDataStructure">The node of the tree</param>
        /// <param name="winningRule">The prevailing rule of the nodes that are already visited</param>
        /// <returns>The prevailing rule, or null if no rule matches</returns>
        private static TldRule? FindWinningRule(
            List<string> parts,
            int index,
            DomainDataStructure domainDataStructure,
            TldRule? winningRule)
        {
            var tldRule = domainDataStructure.TldRule;
            if (tldRule is not null && (winningRule is null || PrevailsOver(tldRule, winningRule)))
            {
                winningRule = tldRule;
            }

            if (index >= parts.Count)
            {
                return winningRule;
            }

            var part = parts[index];
            if (string.IsNullOrEmpty(part))
            {
                return winningRule;
            }

            if (domainDataStructure.TryGetNested(part, out DomainDataStructure? nestedDomainDataStructure))
            {
                winningRule = FindWinningRule(parts, index + 1, nestedDomainDataStructure, winningRule);
            }

            if (domainDataStructure.TryGetNested("*", out nestedDomainDataStructure))
            {
                winningRule = FindWinningRule(parts, index + 1, nestedDomainDataStructure, winningRule);
            }

            return winningRule;
        }

        /// <summary>
        /// Determines whether <paramref name="tldRule"/> prevails over <paramref name="winningRule"/>
        /// </summary>
        /// <remarks>
        /// An exception rule prevails over every other rule, then the rule with the most labels prevails.
        /// The name is only compared so the result does not depend on the order of the rules.
        /// </remarks>
        private static bool PrevailsOver(TldRule tldRule, TldRule winningRule)
        {
            var isException = tldRule.Type == TldRuleType.WildcardException;
            var winningRuleIsException = winningRule.Type == TldRuleType.WildcardException;

            if (isException != winningRuleIsException)
            {
                return isException;
            }

            if (tldRule.LabelCount != winningRule.LabelCount)
            {
                return tldRule.LabelCount > winningRule.LabelCount;
            }

            return string.CompareOrdinal(tldRule.Name, winningRule.Name) > 0;
        }
    }
}
