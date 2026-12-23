using Microsoft.Extensions.Configuration;
using Nager.PublicSuffix.Exceptions;
using Nager.PublicSuffix.Models;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Nager.PublicSuffix.RuleProviders
{
    /// <summary>
    /// LocalFile RuleProvider
    /// </summary>
    public sealed class LocalFileRuleProvider : BaseRuleProvider
    {
        private readonly string _filePath;
        private readonly TldRuleDivisionFilter _tldRuleDivisionFilter;

        /// <summary>
        /// LocalFile RuleProvider
        /// </summary>
        /// <param name="filePath"></param>
        /// <param name="tldRuleDivisionFilter"></param>
        /// <param name="configuration"></param>
        /// <exception cref="ArgumentNullException"><paramref name="filePath"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="filePath"/> is empty.</exception>
        public LocalFileRuleProvider(
            string filePath,
            TldRuleDivisionFilter tldRuleDivisionFilter = TldRuleDivisionFilter.All,
            IConfiguration? configuration = null)
        {
            if (filePath == null)
            {
                throw new ArgumentNullException(nameof(filePath));
            }

            if (string.IsNullOrWhiteSpace(filePath))
            {
                throw new ArgumentException("The file path is empty", nameof(filePath));
            }

            this._filePath = filePath;
            this._tldRuleDivisionFilter = base.GetTldRuleDivisionFilter(configuration, tldRuleDivisionFilter);
        }

        /// <inheritdoc/>
        /// <remarks>
        /// A file without a rule is not valid, like the data of the http rule providers. This also applies to a file
        /// whose rules are all removed by the <see cref="TldRuleDivisionFilter"/>. An empty or truncated file would
        /// otherwise make every domain invalid without any message.
        /// </remarks>
        public override async Task BuildAsync(
            bool ignoreCache = false,
            CancellationToken cancellationToken = default)
        {
            try
            {
                using var fileStream = new FileStream(this._filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
                using var reader = new StreamReader(fileStream);

                //The rules of a previous call are kept
                if (!await base.CreateDomainDataStructureAsync(reader, this._tldRuleDivisionFilter, cancellationToken).ConfigureAwait(false))
                {
                    throw new RuleLoadException($"The rule file {this._filePath} does not contain a rule");
                }
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                //A missing file is a FileNotFoundException or DirectoryNotFoundException, both are an IOException
                throw new RuleLoadException($"Cannot load the rule file {this._filePath}. {exception.Message}", exception);
            }
        }
    }
}
