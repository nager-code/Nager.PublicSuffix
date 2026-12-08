using Nager.PublicSuffix.Models;
using System;

namespace Nager.PublicSuffix
{
    /// <summary>
    /// Domain Info
    /// </summary>
    public class DomainInfo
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

            var labels = fullyQualifiedDomainName.Split('.');

            //For a wildcard exception rule the public suffix is the rule without its left-most label
            var publicSuffixLabelCount = tldRule.LabelCount;
            if (labels.Length < publicSuffixLabelCount)
            {
                throw new ArgumentException($"The domain {fullyQualifiedDomainName} has fewer labels than the public suffix of the rule {tldRule.Name}", nameof(fullyQualifiedDomainName));
            }

            this.FullyQualifiedDomainName = fullyQualifiedDomainName;
            this.TopLevelDomainRule = tldRule;
            this.TopLevelDomain = string.Join(".", labels, labels.Length - publicSuffixLabelCount, publicSuffixLabelCount);

            if (labels.Length == publicSuffixLabelCount)
            {
                //The domain is a public suffix itself, it has no registrable domain
                return;
            }

            var domainIndex = labels.Length - publicSuffixLabelCount - 1;

            this.Domain = labels[domainIndex];
            this.RegistrableDomain = string.Join(".", labels, domainIndex, publicSuffixLabelCount + 1);

            if (domainIndex > 0)
            {
                this.Subdomain = string.Join(".", labels, 0, domainIndex);
            }
        }
    }
}
