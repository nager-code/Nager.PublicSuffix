using Microsoft.Extensions.Configuration;
using Nager.PublicSuffix.Models;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Nager.PublicSuffix.RuleProviders
{
    /// <summary>
    /// LocalFile RuleProvider
    /// </summary>
    public class LocalFileRuleProvider : BaseRuleProvider
    {
        private readonly string _filePath;
        private readonly TldRuleDivisionFilter _tldRuleDivisionFilter;

        /// <summary>
        /// LocalFile RuleProvider
        /// </summary>
        /// <param name="filePath"></param>
        /// <param name="tldRuleDivisionFilter"></param>
        /// <param name="configuration"></param>
        public LocalFileRuleProvider(
            string filePath,
            TldRuleDivisionFilter tldRuleDivisionFilter = TldRuleDivisionFilter.All,
            IConfiguration? configuration = null)
        {
            this._filePath = filePath;
            this._tldRuleDivisionFilter = base.GetTldRuleDivisionFilter(configuration, tldRuleDivisionFilter);
        }

        /// <inheritdoc/>
        public override async Task<bool> BuildAsync(
            bool ignoreCache = false,
            CancellationToken cancellationToken = default)
        {
            if (!File.Exists(this._filePath))
            {
                throw new FileNotFoundException($"Rule file does not exist {this._filePath}");
            }

            using var fileStream = new FileStream(this._filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
            using var reader = new StreamReader(fileStream);

            if (!await base.CreateDomainDataStructureAsync(reader, this._tldRuleDivisionFilter, cancellationToken).ConfigureAwait(false))
            {
                //A file without a rule is valid
                base.CreateDomainDataStructure([]);
            }

            return true;
        }
    }
}
