using System;
using System.Threading;
using System.Threading.Tasks;

namespace Nager.PublicSuffix.RuleProviders.CacheProviders
{
    /// <summary>
    /// ICacheProvider
    /// </summary>
    /// <remarks>
    /// The <see cref="CachedHttpRuleProvider"/> passes the cancellation token of <see cref="IRuleProvider.BuildAsync"/> to every method.
    /// A canceled operation ends with an <see cref="OperationCanceledException"/>, the rule provider does not handle it as an unusable cache.
    /// </remarks>
    public interface ICacheProvider
    {
        /// <summary>
        /// Get the data from the cache
        /// </summary>
        /// <param name="cancellationToken">Token to cancel the operation.</param>
        /// <returns>Returns null if the cache has expired</returns>
        /// <exception cref="OperationCanceledException">The operation was canceled via <paramref name="cancellationToken"/>.</exception>
        Task<string?> GetAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// Store data in the cache
        /// </summary>
        /// <param name="data"></param>
        /// <param name="cancellationToken">Token to cancel the operation, an implementation must keep its previous content in this case.</param>
        /// <returns></returns>
        /// <exception cref="OperationCanceledException">The operation was canceled via <paramref name="cancellationToken"/>.</exception>
        Task SetAsync(string data, CancellationToken cancellationToken = default);

        /// <summary>
        /// Check if the cache is still valid
        /// </summary>
        /// <param name="cancellationToken">Token to cancel the operation.</param>
        /// <returns><c>true</c> if the cache contains data that has not expired</returns>
        /// <exception cref="OperationCanceledException">The operation was canceled via <paramref name="cancellationToken"/>.</exception>
        Task<bool> IsCacheValidAsync(CancellationToken cancellationToken = default);
    }
}
