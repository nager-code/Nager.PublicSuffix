using Microsoft.Extensions.Configuration;
using Nager.PublicSuffix.Exceptions;
using Nager.PublicSuffix.Extensions;
using Nager.PublicSuffix.Models;
using Nager.PublicSuffix.RuleParsers;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Nager.PublicSuffix.RuleProviders
{
    /// <summary>
    /// BaseRuleProvider
    /// </summary>
    public abstract class BaseRuleProvider : IRuleProvider
    {
        private DomainDataStructure? _domainDataStructure;

        /// <inheritdoc/>
        public abstract Task BuildAsync(
            bool ignoreCache = false,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Set the DomainDataStructure with the parsed public suffix list rules
        /// </summary>
        /// <param name="domainDataStructure"></param>
        protected void SetDomainDataStructure(DomainDataStructure domainDataStructure)
        {
            this._domainDataStructure = domainDataStructure ?? throw new ArgumentNullException(nameof(domainDataStructure));
        }

        /// <summary>
        /// Create a DomainDataStructure
        /// </summary>
        /// <param name="rules"></param>
        protected void CreateDomainDataStructure(IEnumerable<TldRule> rules)
        {
            var domainDataStructure = new DomainDataStructure("*", new TldRule("*"));
            domainDataStructure.AddRules(rules);

            this._domainDataStructure = domainDataStructure;
        }

        /// <summary>
        /// Create a DomainDataStructure, the rules are read in small chunks and added on the fly.
        /// Neither the whole data nor a list of all rules is kept in memory.
        /// </summary>
        /// <param name="reader">The reader providing the public suffix list data</param>
        /// <param name="tldRuleDivisionFilter"></param>
        /// <param name="cancellationToken"></param>
        /// <returns><c>false</c> if the data does not contain a rule, the current DomainDataStructure is kept in this case</returns>
        /// <exception cref="RuleLoadException">The data contains an invalid rule, the current DomainDataStructure is kept in this case</exception>
        protected async Task<bool> CreateDomainDataStructureAsync(
            TextReader reader,
            TldRuleDivisionFilter tldRuleDivisionFilter,
            CancellationToken cancellationToken)
        {
            var domainDataStructure = new DomainDataStructure("*", new TldRule("*"));

            var ruleParser = new TldRuleParser(tldRuleDivisionFilter);

            int ruleCount;
            try
            {
                ruleCount = await ruleParser.ParseRulesAsync(reader, domainDataStructure.AddRule, cancellationToken).ConfigureAwait(false);
            }
            catch (FormatException exception)
            {
                throw new RuleLoadException($"The data contains an invalid rule. {exception.Message}", exception);
            }

            if (ruleCount == 0)
            {
                return false;
            }

            this._domainDataStructure = domainDataStructure;

            return true;
        }

        /// <inheritdoc/>
        public DomainDataStructure? GetDomainDataStructure()
        {
            return this._domainDataStructure;
        }

        /// <summary>
        /// Determines the data source URL for the public suffix list.
        /// </summary>
        /// <param name="configuration">Optional configuration source to override the default URL.</param>
        /// <returns>
        /// Returns the configured URL if <c>Nager:PublicSuffix:DataUrl</c> is set; 
        /// otherwise returns the default URL "https://publicsuffix.org/list/public_suffix_list.dat".
        /// </returns>
        protected string GetDataUrl(
            IConfiguration? configuration)
        {
            var url = "https://publicsuffix.org/list/public_suffix_list.dat";

            if (configuration is null)
            {
                return url;
            }

            var tempUrl = configuration["Nager:PublicSuffix:DataUrl"];
            if (string.IsNullOrEmpty(tempUrl))
            {
                return url;
            }

            return tempUrl!;
        }

        /// <summary>
        /// Determines the applicable TLD rule division filter from the configuration.
        /// </summary>
        /// <param name="configuration">Optional configuration source to override the default filter.</param>
        /// <param name="tldRuleDivisionFilter">The default filter used when no configuration value is provided.</param>
        /// <returns>
        /// Returns the configured filter if <c>Nager:PublicSuffix:TldRuleDivisionFilter</c> is set and valid; 
        /// otherwise returns the provided default filter or <see cref="TldRuleDivisionFilter.All"/> if parsing fails.
        /// </returns>
        /// <remarks>The case of the configured value is ignored, <c>icannonly</c> is the same as <c>ICANNOnly</c>.</remarks>
        protected TldRuleDivisionFilter GetTldRuleDivisionFilter(
            IConfiguration? configuration,
            TldRuleDivisionFilter tldRuleDivisionFilter)
        {
            if (configuration is null)
            {
                return tldRuleDivisionFilter;
            }

            var tempTldRuleDivisionFilter = configuration["Nager:PublicSuffix:TldRuleDivisionFilter"];
            if (!string.IsNullOrEmpty(tempTldRuleDivisionFilter))
            {
                //A number is only valid if it is the value of a filter
                if (!Enum.TryParse(tempTldRuleDivisionFilter, ignoreCase: true, out tldRuleDivisionFilter) ||
                    !Enum.IsDefined(typeof(TldRuleDivisionFilter), tldRuleDivisionFilter))
                {
                    return TldRuleDivisionFilter.All;
                }
            }

            return tldRuleDivisionFilter;
        }
    }
}
