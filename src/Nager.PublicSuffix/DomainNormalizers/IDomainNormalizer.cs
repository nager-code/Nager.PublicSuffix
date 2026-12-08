using System.Collections.Generic;

namespace Nager.PublicSuffix.DomainNormalizers
{
    /// <summary>
    /// Interface DomainNormalizer
    /// </summary>
    /// <remarks>
    /// The library has one implementation, the <see cref="DomainNormalizer"/>. It is the default of the <see cref="DomainParser"/>.
    /// </remarks>
    public interface IDomainNormalizer
    {
        /// <summary>
        /// Partly normalize domain and extract FullyNormalizedParts
        /// </summary>
        /// <param name="domain">The input of <see cref="IDomainParser.Parse(string)"/></param>
        /// <param name="partlyNormalizedDomain">The domain in its canonical form and in the notation of the input (unicode or punycode), or null if the domain is invalid</param>
        /// <returns>The labels of the domain in unicode notation and in reverse order, or null if the domain is invalid</returns>
        List<string>? PartlyNormalizeDomainAndExtractFullyNormalizedParts(string domain, out string? partlyNormalizedDomain);
    }
}
