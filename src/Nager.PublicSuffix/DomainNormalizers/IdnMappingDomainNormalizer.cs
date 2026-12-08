using System;
using System.Collections.Generic;
using System.Globalization;

namespace Nager.PublicSuffix.DomainNormalizers
{
    /// <summary>
    /// IdnMapping DomainNormalizer
    /// </summary>
    /// <remarks>
    /// Accepts only a domain, the labels consist of letters, digits, hyphens, underscores and characters outside of ASCII (IDN).
    /// An url (<c>https://example.com</c>), a host with port or path, an email address or a wildcard is not a domain.
    /// The label separators of IDNA (<c>。</c>, <c>．</c> and <c>｡</c>) are handled like a full stop.
    /// </remarks>
    public class IdnMappingDomainNormalizer : IDomainNormalizer
    {
        private readonly IdnMapping _idnMapping = new IdnMapping();

        /// <inheritdoc/>
        public List<string>? PartlyNormalizeDomainAndExtractFullyNormalizedParts(string domain, out string? partlyNormalizedDomain)
        {
            partlyNormalizedDomain = null;

            if (string.IsNullOrWhiteSpace(domain))
            {
                return null;
            }

            domain = DomainNormalizerHelper.RemoveTrailingDot(DomainNormalizerHelper.ReplaceUnicodeLabelSeparators(domain));

            //A second trailing dot is an empty label
            if (domain.Length == 0 || domain[domain.Length - 1] == '.')
            {
                return null;
            }

            if (domain.Length > DomainNormalizerHelper.MaximumDomainLength)
            {
                return null;
            }

            //Without this check a part of an url, a port or a whitespace becomes part of a label
            if (!DomainNormalizerHelper.ContainsOnlyLabelCharacters(domain))
            {
                return null;
            }

            partlyNormalizedDomain = domain.ToLowerInvariant();

            string punycodeConvertedDomain = partlyNormalizedDomain;
            if (partlyNormalizedDomain.Contains("xn--"))
            {
                try
                {
                    punycodeConvertedDomain = this._idnMapping.GetUnicode(partlyNormalizedDomain);
                }
                catch (ArgumentException)
                {
                    //The domain contains invalid punycode
                    partlyNormalizedDomain = null;
                    return null;
                }
            }

            return DomainNormalizerHelper.SplitIntoLabelsInReverseOrder(punycodeConvertedDomain);
        }
    }
}
