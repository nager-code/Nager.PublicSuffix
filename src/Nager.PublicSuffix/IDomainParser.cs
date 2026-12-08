using System;
using System.Diagnostics.CodeAnalysis;

namespace Nager.PublicSuffix
{
    /// <summary>
    /// Domain Parser Interface
    /// </summary>
    public interface IDomainParser
    {
        /// <summary>
        /// Parses a fully qualified domain name (FQDN) and retrieves information about the domain.
        /// </summary>
        /// <param name="fullyQualifiedDomainName">The fully qualified domain name (FQDN) to parse</param>
        /// <remarks>
        /// Follows the algorithm of the Public Suffix List. If no rule matches the top level domain, the implicit rule <c>*</c> prevails
        /// and the last label is used as top level domain, <see cref="IsValidDomain"/> returns false for such a domain.
        /// </remarks>
        /// <returns>
        /// A <see cref="DomainInfo"/> object containing details such as TopLevelDomain, Subdomain, RegistrableDomain,
        /// or null if there is no domain (empty, leading dot, ip address or only a top level domain that is not part of the list).
        /// </returns>
        DomainInfo? Parse(string fullyQualifiedDomainName);

        /// <summary>
        /// Parses a fully qualified domain name (FQDN) and retrieves information about the domain.
        /// </summary>
        /// <param name="fullyQualifiedDomainName">The fully qualified domain name (FQDN) to parse</param>
        /// <remarks>
        /// Follows the algorithm of the Public Suffix List. If no rule matches the top level domain, the implicit rule <c>*</c> prevails
        /// and the last label is used as top level domain.
        /// </remarks>
        /// <returns>
        /// A <see cref="DomainInfo"/> object containing details such as TopLevelDomain, Subdomain, RegistrableDomain,
        /// or null if the host is an ip address or only a top level domain that is not part of the list.
        /// </returns>
        DomainInfo? Parse(Uri fullyQualifiedDomainName);

        /// <summary>
        /// Determines whether the specified <paramref name="fullyQualifiedDomainName"/> is valid.
        /// </summary>
        /// <param name="fullyQualifiedDomainName">The fully qualified domain name (FQDN) to check</param>
        /// <remarks>A domain is only valid if its top level domain is part of the Public Suffix List.</remarks>
        /// <returns><strong>True</strong> if the <paramref name="fullyQualifiedDomainName"/> is valid; otherwise, <strong>false</strong>.</returns>
        bool IsValidDomain(string fullyQualifiedDomainName);

#if NETSTANDARD2_1_OR_GREATER || NET6_0_OR_GREATER

        /// <summary>
        /// Attempts to parse a fully qualified domain name (FQDN) and extract its components.
        /// </summary>
        /// <param name="fullyQualifiedDomainName">The fully qualified domain name (FQDN) to parse</param>
        /// <param name="domainInfo">When successful, contains details about the domain, such as the TopLevelDomain, Subdomain, and RegistrableDomain; otherwise, null.</param>
        /// <returns>True if the FQDN was successfully parsed; false if the TopLevelDomain is invalid or parsing fails.</returns>
        bool TryParse(string fullyQualifiedDomainName, [NotNullWhen(true)] out DomainInfo? domainInfo);

#endif

    }
}