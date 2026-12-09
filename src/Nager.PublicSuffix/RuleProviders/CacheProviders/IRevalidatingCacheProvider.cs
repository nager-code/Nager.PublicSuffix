using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Nager.PublicSuffix.RuleProviders.CacheProviders
{
    /// <summary>
    /// A cache provider that also stores the validators of the cached data, the headers <c>ETag</c> and <c>Last-Modified</c> of the download.
    /// </summary>
    /// <remarks>
    /// After the cache has expired the <see cref="CachedHttpRuleProvider"/> asks the server with the validators whether the list has changed.
    /// If the list is unchanged (status code <c>304 Not Modified</c>), it is not downloaded again: the expiration of the cache starts again
    /// and the rules are built with the data of the cache. This reduces the load on the server of the list.
    /// The <see cref="LocalFileSystemCacheProvider"/> implements this interface.
    /// </remarks>
    public interface IRevalidatingCacheProvider : IStreamingCacheProvider
    {
        /// <summary>
        /// Get the validators of the data in the cache
        /// </summary>
        /// <remarks>
        /// The expiration of the cache is not checked. The validators must belong to the data that <see cref="IStreamingCacheProvider.GetReaderAsync"/> returns:
        /// data that was stored without validators (<see cref="ICacheProvider.SetAsync(string)"/>, <see cref="IStreamingCacheProvider.SetAsync(TextReader, CancellationToken)"/>)
        /// or that was replaced by another writer has no validators.
        /// </remarks>
        /// <param name="cancellationToken"></param>
        /// <returns>Returns null if no data is in the cache or the data has no validators</returns>
        Task<CacheValidators?> GetValidatorsAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// Store the data of the reader in the cache together with the validators of the download
        /// </summary>
        /// <remarks>
        /// The data is validated while it is read like in <see cref="IStreamingCacheProvider.SetAsync(TextReader, CancellationToken)"/>,
        /// an implementation must keep its previous content and its previous validators if <paramref name="data"/> throws an exception.
        /// </remarks>
        /// <param name="data"></param>
        /// <param name="validators">The validators of the response that delivered the data</param>
        /// <param name="cancellationToken"></param>
        Task SetAsync(TextReader data, CacheValidators validators, CancellationToken cancellationToken = default);

        /// <summary>
        /// The server has confirmed that the data in the cache is unchanged (status code <c>304 Not Modified</c>), the expiration of the cache starts again
        /// </summary>
        /// <param name="validators">The validators that were sent to the server, returned by <see cref="GetValidatorsAsync"/></param>
        /// <param name="cancellationToken"></param>
        /// <returns>
        /// <c>false</c> if the cache no longer contains the data of <paramref name="validators"/>, for example because another process has replaced it.
        /// The data is not renewed in this case.
        /// </returns>
        Task<bool> RenewAsync(CacheValidators validators, CancellationToken cancellationToken = default);
    }
}
