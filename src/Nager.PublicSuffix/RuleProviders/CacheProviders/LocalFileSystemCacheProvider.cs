using System;
using System.Buffers;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
#if !NET
using Nager.PublicSuffix.Polyfills;
using System.Text;
#endif

namespace Nager.PublicSuffix.RuleProviders.CacheProviders
{
    /// <summary>
    /// LocalFileSystemCacheProvider, write the data to a cache file in a directory of the user
    /// </summary>
    public sealed class LocalFileSystemCacheProvider : IStreamingCacheProvider
    {
        private const int BufferSize = 4096;
        private const int MaximumReplaceAttempts = 10;
        private const string DefaultDirectoryName = "Nager.PublicSuffix";

        //The clock of a file server can differ from the local clock
        private static readonly TimeSpan MaximumClockDifference = TimeSpan.FromMinutes(5);

        private readonly string _cacheFilePath;
        private readonly bool _createDirectory;
        private readonly TimeSpan _timeToLive;

        /// <summary>
        /// The path of the cache file
        /// </summary>
        public string CacheFilePath { get { return this._cacheFilePath; } }

        /// <summary>
        /// LocalFileSystemCacheProvider
        /// </summary>
        /// <remarks>
        /// The cache file is trusted, everyone who can write it controls the rules of the domain parser.
        /// The default directory belongs therefore to the user and is not the temp directory, which is shared with other users on some systems.
        /// </remarks>
        /// <param name="cacheFileName"></param>
        /// <param name="cachePath">
        /// The directory of the cache file. The default is the directory <c>Nager.PublicSuffix</c> in the local application data of the user
        /// (<c>%LOCALAPPDATA%</c> on Windows, <c>~/.local/share</c> on Linux, <c>~/Library/Application Support</c> on macOS), it is created if it does not exist.
        /// On Linux and macOS only the user can access a directory that is created (<c>rwx------</c>).
        /// A directory that is passed here must exist and should only be writable for the user of the application.
        /// </param>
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

            this._createDirectory = cachePath is null;
            this._cacheFilePath = Path.Combine(cachePath ?? GetDefaultCachePath(), cacheFileName);
        }

        private static string GetDefaultCachePath()
        {
            //The directory does not have to exist, it is created with the first cache file
            var applicationDataPath = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify);
            if (string.IsNullOrEmpty(applicationDataPath))
            {
                //The user has no directory, for example an account without home directory
                return Path.GetTempPath();
            }

            return Path.Combine(applicationDataPath, DefaultDirectoryName);
        }

        private void CreateDirectory()
        {
            var directoryPath = Path.GetDirectoryName(this._cacheFilePath);
            if (string.IsNullOrEmpty(directoryPath) || Directory.Exists(directoryPath))
            {
                return;
            }

#if NET
            if (!OperatingSystem.IsWindows())
            {
                //Only the user can access the cache directory
                Directory.CreateDirectory(directoryPath, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                return;
            }
#else
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                //Only the user can access the cache directory
                UnixDirectory.CreateUserOnlyDirectory(directoryPath!);
                return;
            }
#endif

            Directory.CreateDirectory(directoryPath!);
        }

        /// <inheritdoc/>
        /// <remarks>A cache file with a time stamp in the future is not valid, such a file would never expire.</remarks>
        public Task<bool> IsCacheValidAsync(CancellationToken cancellationToken = default)
        {
            //The time stamp of the file is read synchronously, the token is only checked before
            if (cancellationToken.IsCancellationRequested)
            {
                return Task.FromCanceled<bool>(cancellationToken);
            }

            return Task.FromResult(this.IsCacheFileValid());
        }

        private bool IsCacheFileValid()
        {
            var fileInfo = new FileInfo(this._cacheFilePath);
            if (!fileInfo.Exists)
            {
                return false;
            }

            var utcNow = DateTime.UtcNow;
            var lastWriteTimeUtc = fileInfo.LastWriteTimeUtc;

            if (lastWriteTimeUtc > utcNow.Add(MaximumClockDifference))
            {
                return false;
            }

            return lastWriteTimeUtc > utcNow.Subtract(this._timeToLive);
        }

        /// <inheritdoc/>
        public async Task<string?> GetAsync(CancellationToken cancellationToken = default)
        {
            if (!await this.IsCacheValidAsync(cancellationToken).ConfigureAwait(false))
            {
                return null;
            }

            using var reader = File.OpenText(this._cacheFilePath);
#if NET
            return await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
#else
            return await ReadToEndAsync(reader, cancellationToken).ConfigureAwait(false);
#endif
        }

        /// <inheritdoc/>
        public async Task SetAsync(
            string data,
            CancellationToken cancellationToken = default)
        {
            //The cache file is replaced and not overwritten, a symbolic link at the path of the cache file is not followed
            using var reader = new StringReader(data ?? string.Empty);
            await this.SetAsync(reader, cancellationToken).ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public Task<TextReader?> GetReaderAsync(CancellationToken cancellationToken = default)
        {
            //The file is only opened, the caller reads it with its own cancellation token
            if (cancellationToken.IsCancellationRequested)
            {
                return Task.FromCanceled<TextReader?>(cancellationToken);
            }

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

            if (this._createDirectory)
            {
                this.CreateDirectory();
            }

            try
            {
                var buffer = ArrayPool<char>.Shared.Rent(BufferSize);
                try
                {
                    using var fileStream = new FileStream(temporaryFilePath, FileMode.Create, FileAccess.Write, FileShare.None, BufferSize, FileOptions.Asynchronous);
                    using var streamWriter = new StreamWriter(fileStream);

                    while (true)
                    {
#if NETSTANDARD2_1_OR_GREATER || NET6_0_OR_GREATER
                        //With the cancellation token a pending read of a download ends immediately
                        var charsRead = await data.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false);
#else
                        cancellationToken.ThrowIfCancellationRequested();
                        var charsRead = await data.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false);
#endif
                        if (charsRead == 0)
                        {
                            break;
                        }

#if NETSTANDARD2_1_OR_GREATER || NET6_0_OR_GREATER
                        await streamWriter.WriteAsync(buffer.AsMemory(0, charsRead), cancellationToken).ConfigureAwait(false);
#else
                        await streamWriter.WriteAsync(buffer, 0, charsRead).ConfigureAwait(false);
#endif
                    }

#if NET
                    await streamWriter.FlushAsync(cancellationToken).ConfigureAwait(false);
#else
                    cancellationToken.ThrowIfCancellationRequested();
                    await streamWriter.FlushAsync().ConfigureAwait(false);
#endif
                }
                finally
                {
                    ArrayPool<char>.Shared.Return(buffer);
                }

                await ReplaceCacheFileAsync(temporaryFilePath, this._cacheFilePath, cancellationToken).ConfigureAwait(false);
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

        /// <summary>
        /// Replaces the cache file with the temporary file
        /// </summary>
        /// <remarks>
        /// On Windows the replacement fails while another process replaces the cache file at the same time
        /// (another instance of the application) or has opened it without <see cref="FileShare.Delete"/> (a virus scanner),
        /// the replacement is repeated a few times. On Linux and macOS the rename does not fail for this reason.
        /// </remarks>
        private static async Task ReplaceCacheFileAsync(
            string temporaryFilePath,
            string cacheFilePath,
            CancellationToken cancellationToken)
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
#if NET
                    File.Move(temporaryFilePath, cacheFilePath, overwrite: true);
#else
                    ReplaceCacheFile(temporaryFilePath, cacheFilePath);
#endif
                    return;
                }
                catch (Exception exception) when (attempt < MaximumReplaceAttempts && IsTemporaryReplaceFailure(exception))
                {
                    await Task.Delay(attempt * 10, cancellationToken).ConfigureAwait(false);
                }
            }
        }

        private static bool IsTemporaryReplaceFailure(Exception exception)
        {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                return false;
            }

            //A missing temporary file or directory does not appear by waiting
            if (exception is FileNotFoundException || exception is DirectoryNotFoundException)
            {
                return false;
            }

            return exception is UnauthorizedAccessException || exception is IOException;
        }

#if !NET
        /// <summary>
        /// Reads the data up to the end, <c>ReadToEndAsync</c> with a cancellation token is only available as of .NET 7
        /// </summary>
        private static async Task<string> ReadToEndAsync(TextReader reader, CancellationToken cancellationToken)
        {
            var stringBuilder = new StringBuilder();
            var buffer = ArrayPool<char>.Shared.Rent(BufferSize);
            try
            {
                while (true)
                {
#if NETSTANDARD2_1_OR_GREATER
                    var charsRead = await reader.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false);
#else
                    cancellationToken.ThrowIfCancellationRequested();
                    var charsRead = await reader.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false);
#endif
                    if (charsRead == 0)
                    {
                        return stringBuilder.ToString();
                    }

                    stringBuilder.Append(buffer, 0, charsRead);
                }
            }
            finally
            {
                ArrayPool<char>.Shared.Return(buffer);
            }
        }

        /// <summary>
        /// Replaces the cache file without deleting it first, a reader does not find the cache file missing
        /// and a second process that writes the cache file at the same time does not fail.
        /// <c>File.Move</c> with overwrite is only available as of .NET Core 3.0.
        /// </summary>
        /// <remarks>
        /// <c>File.Replace</c> renames the file on Linux and macOS and uses <c>ReplaceFile</c> on Windows, it requires an existing cache file.
        /// On Linux and macOS the rename replaces a symbolic link at the path of the cache file and not its target.
        /// </remarks>
        private static void ReplaceCacheFile(string temporaryFilePath, string cacheFilePath)
        {
            if (!File.Exists(cacheFilePath))
            {
                try
                {
                    File.Move(temporaryFilePath, cacheFilePath);
                    return;
                }
                catch (IOException) when (File.Exists(cacheFilePath))
                {
                    //Another process has created the cache file in the meantime, it is replaced
                }
            }

            try
            {
                File.Replace(temporaryFilePath, cacheFilePath, destinationBackupFileName: null, ignoreMetadataErrors: true);
            }
            catch (FileNotFoundException) when (File.Exists(temporaryFilePath))
            {
                //File.Replace follows a symbolic link at the path of the cache file, a link without target is removed and its target is not created
                File.Delete(cacheFilePath);
                File.Move(temporaryFilePath, cacheFilePath);
            }
            catch (IOException) when (File.Exists(temporaryFilePath) && IsSymbolicLink(cacheFilePath))
            {
                //On Windows File.Replace does not support a symbolic link at the path of the cache file (ERROR_SYMLINK_NOT_SUPPORTED),
                //the link is removed and its target is not overwritten
                File.Delete(cacheFilePath);
                File.Move(temporaryFilePath, cacheFilePath);
            }
        }

        private static bool IsSymbolicLink(string path)
        {
            try
            {
                //The attributes are those of the link itself and not of its target
                return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                return false;
            }
        }
#endif
    }
}
