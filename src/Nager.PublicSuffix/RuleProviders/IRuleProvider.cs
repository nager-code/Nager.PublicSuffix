using Nager.PublicSuffix.Models;
using System.Threading;
using System.Threading.Tasks;

namespace Nager.PublicSuffix.RuleProviders
{
    /// <summary>
    /// Rule Provider Interface
    /// </summary>
    public interface IRuleProvider
    {
        /// <summary>
        /// Loads and parses the public suffix rules from the data source.
        /// </summary>
        /// <param name="ignoreCache">
        /// If set to <c>true</c>, bypasses the cached data — only applicable when the provider supports caching.
        /// </param>
        /// <param name="cancellationToken">Token to cancel the operation.</param>
        /// <remarks>If the rules cannot be loaded, the rules of a previous successful call are kept.</remarks>
        /// <exception cref="Exceptions.RuleLoadException">
        /// The rules cannot be loaded (source not available, download not completed within the timeout, no rule or an invalid rule in the data,
        /// data that exceeds a limit such as the maximum length of a line),
        /// the cause is available via <see cref="System.Exception.InnerException"/>.
        /// </exception>
        /// <exception cref="System.OperationCanceledException">The operation was canceled via <paramref name="cancellationToken"/>.</exception>
        Task BuildAsync(
            bool ignoreCache = false,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Get the DomainDataStructure
        /// </summary>
        /// <returns></returns>
        DomainDataStructure? GetDomainDataStructure();
    }
}
