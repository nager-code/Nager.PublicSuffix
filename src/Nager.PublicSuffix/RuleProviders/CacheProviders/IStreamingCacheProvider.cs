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
        /// <remarks>The expiration of the cache is not checked, use <see cref="ICacheProvider.IsCacheValid"/> for this</remarks>
        /// <returns>Returns null if no data is in the cache</returns>
        Task<TextReader?> GetReaderAsync();

        /// <summary>
        /// Store the data of the reader in the cache
        /// </summary>
        /// <param name="data"></param>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        Task SetAsync(TextReader data, CancellationToken cancellationToken = default);
    }
}
