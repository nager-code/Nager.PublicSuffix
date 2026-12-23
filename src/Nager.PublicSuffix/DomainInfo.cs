using Nager.PublicSuffix.Models;
using System;

namespace Nager.PublicSuffix
{
    /// <summary>
    /// Domain Info
    /// </summary>
    public sealed class DomainInfo
    {
        /// <summary>
        /// Domain Name without the TLD<para />
        /// e.g. microsoft, google
        /// </summary>
        /// <remarks>Is null if the domain is a public suffix itself, e.g. <c>co.uk</c></remarks>
        public string? Domain { get; }

        /// <summary>
        /// The Top Level Domain (TLD), the public suffix of the domain in the notation of the domain<para />
        /// e.g. com, net, de, co.uk
        /// </summary>
        /// <remarks>
        /// For a wildcard rule this is the public suffix of the domain and not the name of the rule,
        /// e.g. <c>essex.sch.uk</c> for the rule <c>*.sch.uk</c>. The rule is available via <see cref="TopLevelDomainRule"/>.
        /// </remarks>
        public string TopLevelDomain { get; }

        /// <summary>
        /// The Subdomain<para />
        /// e.g. www, mail
        /// </summary>
        /// <remarks>Is null if the domain has no subdomain</remarks>
        public string? Subdomain { get; }

        /// <summary>
        /// The Registrable Domain<para />
        /// e.g. microsoft.com, amazon.co.uk, google.com
        /// </summary>
        /// <remarks>Is null if the domain is a public suffix itself, e.g. <c>co.uk</c></remarks>
        public string? RegistrableDomain { get; }

        /// <summary>
        /// Fully qualified domain name (FQDN)
        /// </summary>
        /// <remarks>
        /// The <see cref="DomainParser"/> returns the domain in its canonical form (lower case, mapping of IDNA) and without trailing dot,
        /// the other properties are parts of this text.
        /// </remarks>
        public string FullyQualifiedDomainName { get; }

        /// <summary>
        /// The matching Rule of the PublicSuffixList
        /// </summary>
        public TldRule TopLevelDomainRule { get; }

        /// <summary>
        /// Domain Info
        /// </summary>
        /// <param name="fullyQualifiedDomainName">The domain, its labels are separated by a full stop</param>
        /// <param name="tldRule">The rule of the Public Suffix List that prevails for the domain</param>
        /// <exception cref="ArgumentNullException"><paramref name="fullyQualifiedDomainName"/> or <paramref name="tldRule"/> is null.</exception>
        /// <exception cref="ArgumentException">
        /// <paramref name="fullyQualifiedDomainName"/> is empty or has fewer labels than the public suffix of <paramref name="tldRule"/>.
        /// </exception>
        public DomainInfo(
            string fullyQualifiedDomainName,
            TldRule tldRule)
        {
            if (fullyQualifiedDomainName == null)
            {
                throw new ArgumentNullException(nameof(fullyQualifiedDomainName));
            }

            if (fullyQualifiedDomainName.Length == 0)
            {
                throw new ArgumentException("The fully qualified domain name is empty", nameof(fullyQualifiedDomainName));
            }

            if (tldRule == null)
            {
                throw new ArgumentNullException(nameof(tldRule));
            }

            //For a wildcard exception rule the public suffix is the rule without its left-most label
            var publicSuffixLabelCount = tldRule.LabelCount;

            //The values are parts of the domain, the position of the dots is sufficient to get them (no array of the labels is required)
            //The index of the dot in front of the public suffix, -1 if the domain is the public suffix
            var publicSuffixSeparatorIndex = fullyQualifiedDomainName.Length;
            for (var i = 0; i < publicSuffixLabelCount; i++)
            {
                if (publicSuffixSeparatorIndex < 0)
                {
                    throw new ArgumentException($"The domain {fullyQualifiedDomainName} has fewer labels than the public suffix of the rule {tldRule.Name}", nameof(fullyQualifiedDomainName));
                }

                publicSuffixSeparatorIndex = LastIndexOfDot(fullyQualifiedDomainName, publicSuffixSeparatorIndex);
            }

            this.FullyQualifiedDomainName = fullyQualifiedDomainName;
            this.TopLevelDomainRule = tldRule;

            if (publicSuffixSeparatorIndex < 0)
            {
                //The domain is a public suffix itself, it has no registrable domain
                this.TopLevelDomain = fullyQualifiedDomainName;
                return;
            }

            //Every rule has a public suffix with at least one label, the dot is in front of the end of the domain
            this.TopLevelDomain = fullyQualifiedDomainName.Substring(publicSuffixSeparatorIndex + 1);

            //The label in front of the public suffix
            var domainStartIndex = LastIndexOfDot(fullyQualifiedDomainName, publicSuffixSeparatorIndex) + 1;

            this.Domain = fullyQualifiedDomainName.Substring(domainStartIndex, publicSuffixSeparatorIndex - domainStartIndex);
            this.RegistrableDomain = fullyQualifiedDomainName.Substring(domainStartIndex);

            if (domainStartIndex > 0)
            {
                this.Subdomain = fullyQualifiedDomainName.Substring(0, domainStartIndex - 1);
            }
        }

        /// <summary>
        /// Returns the index of the last dot in front of <paramref name="endIndex"/>, or -1 if there is no dot
        /// </summary>
        private static int LastIndexOfDot(string value, int endIndex)
        {
            if (endIndex <= 0)
            {
                return -1;
            }

            return value.LastIndexOf('.', endIndex - 1, endIndex);
        }
    }
}
