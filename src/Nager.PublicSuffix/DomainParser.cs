using Nager.PublicSuffix.DomainNormalizers;
using Nager.PublicSuffix.Models;
using Nager.PublicSuffix.RuleProviders;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

namespace Nager.PublicSuffix
{
    /// <summary>
    /// Domain Parser
    /// </summary>
    public class DomainParser : IDomainParser
    {
        private readonly IRuleProvider _ruleProvider;
        private readonly IDomainNormalizer _domainNormalizer;

        /// <summary>
        /// Creates and initializes a DomainParser
        /// </summary>
        /// <param name="ruleProvider">A rule provider from interface <see cref="IRuleProvider"/>.</param>
        /// <param name="domainNormalizer">An <see cref="IDomainNormalizer"/>.</param>
        public DomainParser(
            IRuleProvider ruleProvider,
            IDomainNormalizer? domainNormalizer = default)
        {
            this._ruleProvider = ruleProvider;
            this._domainNormalizer = domainNormalizer ?? new UriDomainNormalizer();
        }

        /// <inheritdoc/>
        public DomainInfo? Parse(Uri fullyQualifiedDomainName)
        {
            // Only an absolute uri has a host
            if (fullyQualifiedDomainName == null || !fullyQualifiedDomainName.IsAbsoluteUri)
            {
                return null;
            }

            // A trailing dot marks a fully qualified domain name, it is not part of the domain (same handling as for a string)
            // The Uri class splits the host at the label separators of IDNA but keeps them in the host
            var partlyNormalizedDomain = DomainNormalizerHelper.RemoveTrailingDot(DomainNormalizerHelper.ReplaceUnicodeLabelSeparators(fullyQualifiedDomainName.Host));
            var normalizedHost = DomainNormalizerHelper.RemoveTrailingDot(fullyQualifiedDomainName.GetComponents(UriComponents.NormalizedHost, UriFormat.UriEscaped)); //Normalize punycode

            // The Uri class accepts characters in a host that are not valid in a label, for example a no-break space
            if (!DomainNormalizerHelper.ContainsOnlyLabelCharacters(partlyNormalizedDomain))
            {
                return null;
            }

            var parts = normalizedHost
                .Split('.')
                .Reverse()
                .ToList();

            return this.GetDomainFromParts(partlyNormalizedDomain, parts);
        }

        /// <inheritdoc/>
        public DomainInfo? Parse(string fullyQualifiedDomainName)
        {
            // A leading dot is an empty label, such a domain has no registrable domain
            if (!string.IsNullOrEmpty(fullyQualifiedDomainName) && DomainNormalizerHelper.IsLabelSeparator(fullyQualifiedDomainName[0]))
            {
                return null;
            }

            var parts = this._domainNormalizer.PartlyNormalizeDomainAndExtractFullyNormalizedParts(fullyQualifiedDomainName, out string? partlyNormalizedDomain);
            if (parts == null)
            {
                return null;
            }

            return this.GetDomainFromParts(partlyNormalizedDomain, parts);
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

            // The checks with the Uri class do not handle the label separators of IDNA in the same way for every host
            fullyQualifiedDomainName = DomainNormalizerHelper.ReplaceUnicodeLabelSeparators(fullyQualifiedDomainName);

            if (Uri.TryCreate(fullyQualifiedDomainName, UriKind.Absolute, out _))
            {
                return false;
            }

            if (!Uri.TryCreate($"http://{fullyQualifiedDomainName}", UriKind.Absolute, out var uri))
            {
                return false;
            }

            if (!uri.DnsSafeHost.Equals(fullyQualifiedDomainName, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (fullyQualifiedDomainName[0] == '*')
            {
                return false;
            }

            var parsedDomainInfo = this.Parse(fullyQualifiedDomainName);
            if (parsedDomainInfo == null)
            {
                return false;
            }

            if (parsedDomainInfo.TopLevelDomainRule == null)
            {
                return false;
            }

            // Only the implicit rule "*" matches, the top level domain is not part of the list
            if (this.IsDefaultRule(parsedDomainInfo.TopLevelDomainRule))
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

        private DomainInfo? GetDomainFromParts(
            string? domain,
            List<string> parts)
        {
            if (domain == null)
            {
                return null;
            }

            // An empty label is not allowed, for example "sub..example.com"
            if (parts == null || parts.Count == 0 || parts.Any(x => x.Equals(string.Empty)))
            {
                return null;
            }

            var domainDataStructure = this._ruleProvider.GetDomainDataStructure();
            if (domainDataStructure == null || domainDataStructure.TldRule == null)
            {
                throw new InvalidOperationException("The rules are not loaded, call BuildAsync of the rule provider first");
            }

            var matches = new List<TldRule>();
            this.FindMatches(parts, domainDataStructure, matches);

            // Sort so exceptions are first, then by biggest label count (with wildcards at bottom) 
            var sortedMatches = matches.OrderByDescending(x => x.Type == TldRuleType.WildcardException ? 1 : 0)
                .ThenByDescending(x => x.LabelCount)
                .ThenByDescending(x => x.Name, StringComparer.Ordinal);

            var winningRule = sortedMatches.FirstOrDefault();
            if (winningRule == null)
            {
                return null;
            }

            // Domain is TLD, the domain info contains the domain as top level domain but no registrable domain
            if (parts.Count == winningRule.LabelCount)
            {
                parts.Reverse();
                var tld = string.Join(".", parts);

                if (winningRule.Type == TldRuleType.Wildcard)
                {
                    if (winningRule == domainDataStructure.TldRule)
                    {
                        return null;
                    }

                    if (tld.EndsWith(winningRule.Name.Substring(1), StringComparison.Ordinal))
                    {
                        return new DomainInfo(domain, winningRule);
                    }
                }
                else
                {
                    if (tld.Equals(winningRule.Name))
                    {
                        return new DomainInfo(domain, winningRule);
                    }
                }

                return null;
            }

            // No rule of the list matches, the implicit rule "*" prevails and the last label is the public suffix
            if (winningRule == domainDataStructure.TldRule && IsIpAddress(domain))
            {
                return null;
            }

            return new DomainInfo(domain, winningRule);
        }

        private bool IsDefaultRule(TldRule tldRule)
        {
            var domainDataStructure = this._ruleProvider.GetDomainDataStructure();

            return ReferenceEquals(tldRule, domainDataStructure?.TldRule);
        }

        private static bool IsIpAddress(string domain)
        {
            var hostNameType = Uri.CheckHostName(domain);

            return hostNameType == UriHostNameType.IPv4 || hostNameType == UriHostNameType.IPv6;
        }

        private void FindMatches(
            IEnumerable<string> parts,
            DomainDataStructure domainDataStructure,
            List<TldRule> matches)
        {
            if (domainDataStructure.TldRule != null)
            {
                matches.Add(domainDataStructure.TldRule);
            }

            var part = parts.FirstOrDefault();
            if (string.IsNullOrEmpty(part))
            {
                return;
            }

            if (domainDataStructure.TryGetNested(part!, out DomainDataStructure? nestedDomainDataStructure))
            {
                this.FindMatches(parts.Skip(1), nestedDomainDataStructure!, matches);
            }

            if (domainDataStructure.TryGetNested("*", out nestedDomainDataStructure))
            {
                this.FindMatches(parts.Skip(1), nestedDomainDataStructure!, matches);
            }
        }
    }
}
