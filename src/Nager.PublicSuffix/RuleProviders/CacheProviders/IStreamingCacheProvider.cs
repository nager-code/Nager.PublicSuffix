using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Nager.PublicSuffix.RuleProviders.CacheProviders
{
    /// <summary>
    /// A cache provider that can read and write the data in small chunks.
    /// With this the whole public suffix list never has to be in memory as a single string.
    /// </summary>
    public interface IStreamingCacheProvider : ICacheProvider
    {
        /// <summary>
        /// Get a reader for the data in the cache
        /// </summary>
        /// <remarks>
        /// The expiration of the cache is not checked, use <see cref="ICacheProvider.IsCacheValidAsync"/> for this.
        /// The <see cref="CachedHttpRuleProvider"/> uses the expired data if the download fails and no rules are loaded yet.
        /// </remarks>
        /// <param name="cancellationToken">Token to cancel the operation.</param>
        /// <returns>Returns null if no data is in the cache</returns>
        /// <exception cref="System.OperationCanceledException">The operation was canceled via <paramref name="cancellationToken"/>.</exception>
        Task<TextReader?> GetReaderAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// Store the data of the reader in the cache
        /// </summary>
        /// <remarks>
        /// The data is validated while it is read, <paramref name="data"/> throws an exception instead of reporting the end of the data
        /// if the data is not a valid public suffix list. An implementation must keep its previous content in this case.
        /// </remarks>
        /// <param name="data"></param>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        Task SetAsync(TextReader data, CancellationToken cancellationToken = default);
    }
}
