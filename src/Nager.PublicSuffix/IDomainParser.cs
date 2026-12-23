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
        /// <para>
        /// The domain is converted to its canonical form with the Unicode IDNA Compatibility Processing (UTS #46) before the rules are applied,
        /// as a browser does it: upper case becomes lower case, a compatibility character like a fullwidth letter is replaced and
        /// an invisible character like a soft hyphen is removed. The <see cref="DomainInfo"/> contains the canonical form in the notation of the input (unicode or punycode).
        /// The Unicode tables are part of the library, the result does not depend on the operating system.
        /// </para>
        /// </remarks>
        /// <returns>
        /// A <see cref="DomainInfo"/> object containing details such as TopLevelDomain, Subdomain, RegistrableDomain,
        /// or null if there is no valid domain (empty, empty label, invalid characters, more than 253 characters, ip address, not valid for IDNA or only a top level domain that is not part of the list).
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
        /// <para>
        /// The host is converted to its canonical form like the domain of <see cref="Parse(string)"/>. A host with characters outside of ASCII
        /// is read from <see cref="Uri.OriginalString"/> because the Uri class changes such a host in a way that depends on the operating system.
        /// </para>
        /// <para>
        /// The <see cref="DomainNormalizers.IDomainNormalizer"/> of the <see cref="DomainParser"/>, also an own one, gets the host of the uri
        /// and decides about it like about the input of <see cref="Parse(string)"/>.
        /// </para>
        /// </remarks>
        /// <returns>
        /// A <see cref="DomainInfo"/> object containing details such as TopLevelDomain, Subdomain, RegistrableDomain,
        /// or null if the uri has no host (null or relative uri), the host has more than 253 characters, is an ip address, is not valid for IDNA or only a top level domain that is not part of the list.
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