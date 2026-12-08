using Nager.PublicSuffix.Unicode;
using System.Collections.Generic;

namespace Nager.PublicSuffix.DomainNormalizers
{
    /// <summary>
    /// IdnMapping DomainNormalizer
    /// </summary>
    /// <remarks>
    /// Accepts only a domain, the labels consist of letters, digits, hyphens, underscores and characters outside of ASCII (IDN).
    /// An url (<c>https://example.com</c>), a host with port or path, an email address or a wildcard is not a domain.
    /// The label separators of IDNA (<c>。</c>, <c>．</c> and <c>｡</c>) are handled like a full stop.
    /// <para>
    /// The domain is converted to its canonical form with the mapping of IDNA (UTS #46): upper case becomes lower case,
    /// a character like a fullwidth letter is replaced and an invisible character like a soft hyphen is removed.
    /// A domain with a character that IDNA does not allow or with invalid punycode is not a domain.
    /// The mapping uses the Unicode tables of this library and not the class <see cref="System.Globalization.IdnMapping"/>,
    /// the result is the same on every operating system.
    /// </para>
    /// </remarks>
    public class IdnMappingDomainNormalizer : IDomainNormalizer
    {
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

            if (!DomainNormalizerHelper.TryMapDomain(domain, out var mappedDomain, out var labels))
            {
                return null;
            }

            partlyNormalizedDomain = mappedDomain;

            return labels;
        }
    }
}
