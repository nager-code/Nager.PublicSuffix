using System;
using System.Collections.Generic;

namespace Nager.PublicSuffix.DomainNormalizers
{
    /// <summary>
    /// Uri DomainNormalizer
    /// </summary>
    /// <remarks>
    /// Accepts a domain or an url that starts with <c>http://</c> or <c>https://</c>, of an url the host is used.
    /// Without such a scheme the input must be a domain, the labels consist of letters, digits, hyphens, underscores and characters outside of ASCII (IDN).
    /// A host with port or path (<c>example.com:80</c>), an email address or a wildcard is not a domain.
    /// The label separators of IDNA (<c>。</c>, <c>．</c> and <c>｡</c>) are handled like a full stop.
    /// <para>
    /// The domain is converted to its canonical form with the mapping of IDNA (UTS #46): upper case becomes lower case,
    /// a character like a fullwidth letter is replaced and an invisible character like a soft hyphen is removed.
    /// A domain with a character that IDNA does not allow or with invalid punycode is not a domain.
    /// The mapping uses the Unicode tables of this library, the result is the same on every operating system.
    /// The Uri class only checks if the domain can be the host of an uri and decides where the host of an url is.
    /// </para>
    /// </remarks>
    public class UriDomainNormalizer : IDomainNormalizer
    {
        /// <inheritdoc/>
        public List<string>? PartlyNormalizeDomainAndExtractFullyNormalizedParts(
            string domain,
            out string? partlyNormalizedDomain)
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

            List<string>? labels;

            if (!domain.StartsWith("https://", StringComparison.OrdinalIgnoreCase) && !domain.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            {
                if (domain.Length > DomainNormalizerHelper.MaximumDomainLength)
                {
                    return null;
                }

                //Without this check the Uri class extracts the host of an input like "user@example.com" or "example.com:80"
                if (!DomainNormalizerHelper.ContainsOnlyLabelCharacters(domain))
                {
                    return null;
                }

                if (!DomainNormalizerHelper.TryMapDomain(domain, out var mappedDomain, out labels))
                {
                    return null;
                }

                //The domain is invalid if it cannot be the host of an uri
                if (!Uri.TryCreate($"https://{mappedDomain}", UriKind.Absolute, out _))
                {
                    return null;
                }

                partlyNormalizedDomain = mappedDomain;

                return labels;
            }

            if (!Uri.TryCreate(domain, UriKind.Absolute, out Uri? uri))
            {
                return null;
            }

            //The Uri class changes a host with characters outside of ASCII, the host is read from the url as it is written
            if (!DomainNormalizerHelper.TryGetHost(uri, out var host))
            {
                return null;
            }

            //The host of an url can end with a dot (https://example.com./path)
            //The Uri class accepts characters in a host that are not valid in a label, for example a no-break space
            host = DomainNormalizerHelper.RemoveTrailingDot(DomainNormalizerHelper.ReplaceUnicodeLabelSeparators(host));
            if (host.Length == 0 || host[host.Length - 1] == '.' || !DomainNormalizerHelper.ContainsOnlyLabelCharacters(host))
            {
                return null;
            }

            //An url can be longer than a domain, the limit applies to its host
            if (host.Length > DomainNormalizerHelper.MaximumDomainLength)
            {
                return null;
            }

            if (!DomainNormalizerHelper.TryMapDomain(host, out var mappedHost, out labels))
            {
                return null;
            }

            partlyNormalizedDomain = mappedHost;

            return labels;
        }
    }
}
