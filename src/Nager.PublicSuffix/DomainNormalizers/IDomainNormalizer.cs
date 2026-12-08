using System.Collections.Generic;

namespace Nager.PublicSuffix.DomainNormalizers
{
    /// <summary>
    /// Interface DomainNormalizer
    /// </summary>
    public interface IDomainNormalizer
    {
        /// <summary>
        /// Partly normalize domain and extract FullyNormalizedParts
        /// </summary>
        /// <param name="domain"></param>
        /// <param name="partlyNormalizedDomain"></param>
        /// <returns>The labels of the domain in reverse order, or null if the domain is invalid</returns>
        List<string>? PartlyNormalizeDomainAndExtractFullyNormalizedParts(string domain, out string? partlyNormalizedDomain);
    }
}
