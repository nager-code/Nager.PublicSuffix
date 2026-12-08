using Nager.PublicSuffix.Extensions;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Nager.PublicSuffix.DomainNormalizers
{
    /// <summary>
    /// IdnMapping DomainNormalizer
    /// </summary>
    /// <remarks>
    /// Accepts only a domain, the labels consist of letters, digits, hyphens, underscores and characters outside of ASCII (IDN).
    /// An url (<c>https://example.com</c>), a host with port or path, an email address or a wildcard is not a domain.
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

            domain = domain.TrimEnd('.');

            if (string.IsNullOrEmpty(domain))
            {
                return null;
            }

            //Without this check a part of an url, a port or a whitespace becomes part of a label
            for (var i = 0; i < domain.Length; i++)
            {
                var character = domain[i];
                if (character == '.')
                {
                    continue;
                }

                if (char.IsSurrogate(character))
                {
                    //A surrogate is only valid as pair
                    if (!char.IsHighSurrogate(character) || i + 1 == domain.Length || !char.IsLowSurrogate(domain[i + 1]))
                    {
                        return null;
                    }

                    i++;
                    continue;
                }

                if (!character.IsValidLabelCharacter())
                {
                    return null;
                }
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

            return punycodeConvertedDomain
                .Split('.')
                .Reverse()
                .ToList();
        }
    }
}
