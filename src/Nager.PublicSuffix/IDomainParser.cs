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
        /// <para>
        /// The input must be a domain, a single trailing dot and the label separators of IDNA (<c>。</c>, <c>．</c> and <c>｡</c>) are accepted.
        /// A host with port or path (<c>example.com:80</c>) or an email address is not a domain. The default normalizer
        /// accepts in addition an url that starts with <c>http://</c> or <c>https://</c> and uses its host.
        /// </para>
        /// </remarks>
        /// <returns>
        /// A <see cref="DomainInfo"/> object containing details such as TopLevelDomain, Subdomain, RegistrableDomain,
        /// or null if there is no valid domain (empty, empty label, invalid characters, more than 253 characters, ip address or only a top level domain that is not part of the list).
        /// An invalid domain never causes an exception.
        /// </returns>
        /// <exception cref="InvalidOperationException">The rules of the rule provider are not loaded.</exception>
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
        /// or null if the uri has no host (null or relative uri), the host has more than 253 characters, is an ip address or only a top level domain that is not part of the list.
        /// </returns>
        /// <exception cref="InvalidOperationException">The rules of the rule provider are not loaded.</exception>
        DomainInfo? Parse(Uri fullyQualifiedDomainName);

        /// <summary>
        /// Determines whether the specified <paramref name="fullyQualifiedDomainName"/> is valid.
        /// </summary>
        /// <param name="fullyQualifiedDomainName">The fully qualified domain name (FQDN) to check</param>
        /// <remarks>
        /// A domain is valid if <see cref="Parse(string)"/> returns a registrable domain for it and its top level domain is part of the Public Suffix List.
        /// An url is not a domain, also if the domain normalizer accepts it.
        /// </remarks>
        /// <returns><strong>True</strong> if the <paramref name="fullyQualifiedDomainName"/> is valid; otherwise, <strong>false</strong>.</returns>
        /// <exception cref="InvalidOperationException">The rules of the rule provider are not loaded.</exception>
        bool IsValidDomain(string fullyQualifiedDomainName);

        /// <summary>
        /// Attempts to parse a fully qualified domain name (FQDN) and extract its components.
        /// </summary>
        /// <param name="fullyQualifiedDomainName">The fully qualified domain name (FQDN) to parse</param>
        /// <param name="domainInfo">When successful, contains details about the domain, such as the TopLevelDomain, Subdomain, and RegistrableDomain; otherwise, null.</param>
        /// <remarks>
        /// Succeeds if <see cref="Parse(string)"/> returns a registrable domain and the top level domain is part of the Public Suffix List,
        /// these are the same domains as for <see cref="IsValidDomain"/>. An url is not a domain, also if the domain normalizer accepts it.
        /// </remarks>
        /// <returns>True if the FQDN was successfully parsed; false if the TopLevelDomain is invalid or parsing fails.</returns>
        /// <exception cref="InvalidOperationException">The rules of the rule provider are not loaded.</exception>
        bool TryParse(string fullyQualifiedDomainName, [NotNullWhen(true)] out DomainInfo? domainInfo);
    }
}