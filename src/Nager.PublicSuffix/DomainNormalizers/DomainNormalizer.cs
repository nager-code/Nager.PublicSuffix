using System;
using System.Collections.Generic;

namespace Nager.PublicSuffix.DomainNormalizers
{
    /// <summary>
    /// The domain normalizer of the library, it checks the input and splits it into labels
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
    /// </para>
    /// <para>
    /// A domain is not checked with the host name rules of the <see cref="Uri"/> class, a name like <c>mail.dkim1._domainkey.example.com</c> is valid.
    /// The <see cref="Uri"/> class only decides where the host of an url is, an url that it does not accept is invalid.
    /// </para>
    /// </remarks>
    public class DomainNormalizer : IDomainNormalizer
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

            domain = DomainNormalizerHelper.ReplaceUnicodeLabelSeparators(domain);

            if (domain.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || domain.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            {
                if (!Uri.TryCreate(domain, UriKind.Absolute, out Uri? uri))
                {
                    return null;
                }

                //The Uri class changes a host with characters outside of ASCII, the host is read from the url as it is written
                if (!DomainNormalizerHelper.TryGetHost(uri, out var host))
                {
                    return null;
                }

                //An url can be longer than a domain, the checks apply to its host
                domain = host;
            }

            //A trailing dot marks a fully qualified domain name, it is not part of the domain
            domain = DomainNormalizerHelper.RemoveTrailingDot(domain);

            //A second trailing dot is an empty label
            if (domain.Length == 0 || domain[domain.Length - 1] == '.')
            {
                return null;
            }

            if (domain.Length > DomainNormalizerHelper.MaximumDomainLength)
            {
                return null;
            }

            //Without this check a port, a path or a whitespace becomes part of a label ("example.com:80", "user@example.com")
            //The Uri class also accepts characters in the host of an url that are not valid in a label, for example a no-break space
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
