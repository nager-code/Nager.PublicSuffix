using System;
using System.Collections.Generic;
using System.Linq;

namespace Nager.PublicSuffix.DomainNormalizers
{
    /// <summary>
    /// Uri DomainNormalizer
    /// </summary>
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

            domain = domain.TrimEnd('.');

            if (string.IsNullOrEmpty(domain))
            {
                return null;
            }

            //We use Uri methods to normalize host (So Punycode is converted to UTF-8)
            if (!domain.StartsWith("https://", StringComparison.OrdinalIgnoreCase) && !domain.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            {
                domain = $"https://{domain}";
            }

            //The domain is invalid if it cannot be the host of an uri
            if (!Uri.TryCreate(domain, UriKind.Absolute, out Uri? uri))
            {
                return null;
            }

            partlyNormalizedDomain = uri.Host;
            var normalizedHost = uri.GetComponents(UriComponents.NormalizedHost, UriFormat.UriEscaped); //Normalize punycode

            return normalizedHost
                .Split('.')
                .Reverse()
                .ToList();
        }
    }
}
