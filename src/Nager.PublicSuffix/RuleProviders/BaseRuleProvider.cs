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
        private readonly SemaphoreSlim _buildLock = new SemaphoreSlim(1, 1);
        private int _completedBuildCount;

        /// <inheritdoc/>
        public abstract Task BuildAsync(
            bool ignoreCache = false,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Set the DomainDataStructure with the parsed public suffix list rules
        /// </summary>
        /// <param name="domainDataStructure">The root of the tree, it requires the rule <c>*</c> (<c>new DomainDataStructure("*", new TldRule("*"))</c>)</param>
        /// <exception cref="ArgumentNullException"><paramref name="domainDataStructure"/> is null.</exception>
        /// <exception cref="ArgumentException">The root has not the rule <c>*</c>, without this rule no domain can be parsed.</exception>
        protected void SetDomainDataStructure(DomainDataStructure domainDataStructure)
        {
            if (domainDataStructure == null)
            {
                throw new ArgumentNullException(nameof(domainDataStructure));
            }

            if (domainDataStructure.TldRule == null || domainDataStructure.TldRule.Name != "*")
            {
                throw new ArgumentException("The root of the DomainDataStructure requires the rule *, create it with new DomainDataStructure(\"*\", new TldRule(\"*\"))", nameof(domainDataStructure));
            }

            this._domainDataStructure = domainDataStructure;
        }

        /// <summary>
        /// Create a DomainDataStructure
        /// </summary>
        /// <param name="rules"></param>
        /// <exception cref="ArgumentNullException"><paramref name="rules"/> is null.</exception>
        protected void CreateDomainDataStructure(IEnumerable<TldRule> rules)
        {
            if (rules == null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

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

        /// <summary>
        /// Runs <paramref name="build"/>, two builds of the rule provider never run at the same time
        /// </summary>
        /// <remarks>
        /// A call that has to wait for a running build returns without running <paramref name="build"/>
        /// if <paramref name="useRulesOfRunningBuild"/> is <c>true</c> and the running build loads the rules,
        /// they are not older than the rules this call would load. If the running build fails, <paramref name="build"/> runs.
        /// </remarks>
        /// <param name="build">Loads the rules</param>
        /// <param name="useRulesOfRunningBuild">False if the call must load the rules itself, for example to bypass the cache</param>
        /// <param name="cancellationToken">Cancels the wait for a running build and is passed to <paramref name="build"/> by the caller</param>
        private protected async Task RunBuildAsync(
            Func<Task> build,
            bool useRulesOfRunningBuild,
            CancellationToken cancellationToken)
        {
            var completedBuildCount = Volatile.Read(ref this._completedBuildCount);

            await this._buildLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                //A build that ran while this call waited has loaded the rules
                if (useRulesOfRunningBuild && Volatile.Read(ref this._completedBuildCount) != completedBuildCount)
                {
                    return;
                }

                await build().ConfigureAwait(false);

                Interlocked.Increment(ref this._completedBuildCount);
            }
            finally
            {
                this._buildLock.Release();
            }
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
        /// Returns the configured filter if <c>Nager:PublicSuffix:TldRuleDivisionFilter</c> is set;
        /// otherwise returns the provided default filter.
        /// </returns>
        /// <remarks>The case of the configured value is ignored, <c>icannonly</c> is the same as <c>ICANNOnly</c>.</remarks>
        /// <exception cref="InvalidOperationException">
        /// The configured value is not a <see cref="TldRuleDivisionFilter"/>, a typing error must not load other rules than intended.
        /// </exception>
        protected TldRuleDivisionFilter GetTldRuleDivisionFilter(
            IConfiguration? configuration,
            TldRuleDivisionFilter tldRuleDivisionFilter)
        {
            if (configuration is null)
            {
                return tldRuleDivisionFilter;
            }

            const string configurationKey = "Nager:PublicSuffix:TldRuleDivisionFilter";

            var configuredValue = configuration[configurationKey];
            if (string.IsNullOrWhiteSpace(configuredValue))
            {
                return tldRuleDivisionFilter;
            }

            //A number is only valid if it is the value of a filter, a list of values is never valid
            if (configuredValue!.IndexOf(',') >= 0 ||
                !Enum.TryParse(configuredValue, ignoreCase: true, out TldRuleDivisionFilter configuredFilter) ||
                !Enum.IsDefined(typeof(TldRuleDivisionFilter), configuredFilter))
            {
                var validValues = string.Join(", ", Enum.GetNames(typeof(TldRuleDivisionFilter)));

                throw new InvalidOperationException($"The configuration value '{configuredValue}' of {configurationKey} is not valid, valid values are {validValues}");
            }

            return configuredFilter;
        }
    }
}
