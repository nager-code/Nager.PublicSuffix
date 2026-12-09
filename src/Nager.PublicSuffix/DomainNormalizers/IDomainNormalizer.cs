using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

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
        /// Checks the input and converts it to the canonical form of a domain
        /// </summary>
        /// <param name="domain">
        /// The input of <see cref="IDomainParser.Parse(string)"/>, <see cref="IDomainParser.TryParse"/> and <see cref="IDomainParser.IsValidDomain"/>,
        /// or the host of the uri of <see cref="IDomainParser.Parse(System.Uri)"/> (<see cref="System.Uri.Host"/>, a host with characters outside of ASCII as it is written in the uri)
        /// </param>
        /// <param name="normalizedDomain">The domain in its canonical form and in the notation of the input (unicode or punycode), a label in punycode stays in punycode (<c>xn--mnchen-3ya.de</c>)</param>
        /// <param name="labels">
        /// The labels of the domain in unicode notation and in reverse order (<c>de</c>, <c>münchen</c>), the rules are compared with them.
        /// The <see cref="DomainParser"/> does not change the list, an implementation can return the same list for several calls.
        /// </param>
        /// <returns>False if the input is not a valid domain</returns>
        bool TryNormalize(
            string domain,
            [NotNullWhen(true)] out string? normalizedDomain,
            [NotNullWhen(true)] out List<string>? labels);
    }
}
