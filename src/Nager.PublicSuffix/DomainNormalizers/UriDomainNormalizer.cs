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

            //We use Uri methods to normalize host (So Punycode is converted to UTF-8)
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

                domain = $"https://{domain}";
            }

            //The domain is invalid if it cannot be the host of an uri
            if (!Uri.TryCreate(domain, UriKind.Absolute, out Uri? uri))
            {
                return null;
            }

            //The host of an url can end with a dot (https://example.com./path)
            //The Uri class accepts characters in a host that are not valid in a label, for example a no-break space
            var host = DomainNormalizerHelper.RemoveTrailingDot(uri.Host);
            if (host.Length == 0 || host[host.Length - 1] == '.' || !DomainNormalizerHelper.ContainsOnlyLabelCharacters(host))
            {
                return null;
            }

            //An url can be longer than a domain, the limit applies to its host
            if (host.Length > DomainNormalizerHelper.MaximumDomainLength)
            {
                return null;
            }

            partlyNormalizedDomain = host;
            var normalizedHost = DomainNormalizerHelper.RemoveTrailingDot(uri.GetComponents(UriComponents.NormalizedHost, UriFormat.UriEscaped)); //Normalize punycode

            return DomainNormalizerHelper.SplitIntoLabelsInReverseOrder(normalizedHost);
        }
    }
}
