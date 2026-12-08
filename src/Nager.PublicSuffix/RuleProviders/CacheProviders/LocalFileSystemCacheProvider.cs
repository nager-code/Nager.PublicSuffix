using System;
using System.Buffers;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Nager.PublicSuffix.RuleProviders.CacheProviders
{
    /// <summary>
    /// LocalFileSystemCacheProvider, write the data to a cache file in the temp directory
    /// </summary>
    public class LocalFileSystemCacheProvider : IStreamingCacheProvider
    {
        private const int BufferSize = 4096;

        private readonly string _cacheFilePath;
        private readonly TimeSpan _timeToLive;

        /// <summary>
        /// LocalFileSystemCacheProvider
        /// </summary>
        /// <param name="cacheFileName"></param>
        /// <param name="cachePath">The path of the cache file, default use the temp path of the os</param>
        /// <param name="cacheTimeToLive"></param>
        public LocalFileSystemCacheProvider(
            string cacheFileName = "publicsuffixcache.dat",
            string? cachePath = null,
            TimeSpan? cacheTimeToLive = null)
        {
            if (cacheTimeToLive.HasValue)
            {
                this._timeToLive = cacheTimeToLive.Value;
            }
            else
            {
                this._timeToLive = TimeSpan.FromDays(1);
            }

            var tempPath = cachePath ?? Path.GetTempPath();
            this._cacheFilePath = Path.Combine(tempPath, cacheFileName);
        }

        /// <inheritdoc/>
        public bool IsCacheValid()
        {
            var cacheInvalid = true;

            var fileInfo = new FileInfo(this._cacheFilePath);
            if (fileInfo.Exists)
            {
                if (fileInfo.LastWriteTimeUtc > DateTime.UtcNow.Subtract(this._timeToLive))
                {
                    cacheInvalid = false;
                }
            }

            return !cacheInvalid;
        }

        /// <inheritdoc/>
        public async Task<string?> GetAsync()
        {
            if (!this.IsCacheValid())
            {
                return null;
            }

            using var reader = File.OpenText(this._cacheFilePath);
            return await reader.ReadToEndAsync().ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public async Task SetAsync(string data)
        {
            using var streamWriter = File.CreateText(this._cacheFilePath);
            await streamWriter.WriteAsync(data).ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public Task<TextReader?> GetReaderAsync()
        {
            try
            {
                //FileShare.Delete allows the replacement of the cache file while it is read
                var fileStream = new FileStream(this._cacheFilePath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);
                return Task.FromResult<TextReader?>(new StreamReader(fileStream));
            }
            catch (FileNotFoundException)
            {
                return Task.FromResult<TextReader?>(null);
            }
            catch (DirectoryNotFoundException)
            {
                return Task.FromResult<TextReader?>(null);
            }
        }

        /// <inheritdoc/>
        public async Task SetAsync(
            TextReader data,
            CancellationToken cancellationToken = default)
        {
            //Write into a temporary file first, an aborted download must not leave an incomplete cache file
            var temporaryFilePath = $"{this._cacheFilePath}.{Guid.NewGuid():N}.tmp";

            try
            {
                var buffer = ArrayPool<char>.Shared.Rent(BufferSize);
                try
                {
                    using var fileStream = new FileStream(temporaryFilePath, FileMode.Create, FileAccess.Write, FileShare.None, BufferSize, FileOptions.Asynchronous);
                    using var streamWriter = new StreamWriter(fileStream);

                    while (true)
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        var charsRead = await data.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false);
                        if (charsRead == 0)
                        {
                            break;
                        }

                        await streamWriter.WriteAsync(buffer, 0, charsRead).ConfigureAwait(false);
                    }

                    await streamWriter.FlushAsync().ConfigureAwait(false);
                }
                finally
                {
                    ArrayPool<char>.Shared.Return(buffer);
                }

#if NET
                File.Move(temporaryFilePath, this._cacheFilePath, overwrite: true);
#else
                File.Delete(this._cacheFilePath);
                File.Move(temporaryFilePath, this._cacheFilePath);
#endif
            }
            catch
            {
                try
                {
                    File.Delete(temporaryFilePath);
                }
                catch (IOException)
                {
                    //The failure of the cleanup must not hide the original exception
                }

                throw;
            }
        }
    }
}
