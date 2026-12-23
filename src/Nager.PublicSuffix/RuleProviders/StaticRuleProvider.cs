using Nager.PublicSuffix.Models;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Nager.PublicSuffix.RuleProviders
{
    /// <summary>
    /// Static RuleProvider
    /// </summary>
    public sealed class StaticRuleProvider : BaseRuleProvider
    {
        /// <summary>
        /// Static RuleProvider
        /// </summary>
        /// <param name="domainDataStructure">The root of the tree, it requires the rule <c>*</c> (<c>new DomainDataStructure("*", new TldRule("*"))</c>)</param>
        /// <exception cref="System.ArgumentNullException"><paramref name="domainDataStructure"/> is null.</exception>
        /// <exception cref="System.ArgumentException">The root has not the rule <c>*</c>.</exception>
        public StaticRuleProvider(DomainDataStructure domainDataStructure)
        {
            base.SetDomainDataStructure(domainDataStructure);
        }

        /// <summary>
        /// Static RuleProvider
        /// </summary>
        /// <param name="rules"></param>
        /// <exception cref="System.ArgumentNullException"><paramref name="rules"/> is null.</exception>
        public StaticRuleProvider(IEnumerable<TldRule> rules)
        {
            base.CreateDomainDataStructure(rules);
        }

        /// <inheritdoc/>
        public override Task BuildAsync(
            bool ignoreCache = false,
            CancellationToken cancellationToken = default)
        {
            //The rules are available since the creation
            return Task.CompletedTask;
        }
    }
}
