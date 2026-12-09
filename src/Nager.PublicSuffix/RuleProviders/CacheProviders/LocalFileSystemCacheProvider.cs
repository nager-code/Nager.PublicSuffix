using System;
using System.Buffers;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
#if !NET
using Nager.PublicSuffix.Polyfills;
using System.Runtime.InteropServices;
#endif

namespace Nager.PublicSuffix.RuleProviders.CacheProviders
{
    /// <summary>
    /// LocalFileSystemCacheProvider, write the data to a cache file in a directory of the user
    /// </summary>
    /// <remarks>
    /// The validators of a download (<c>ETag</c>, <c>Last-Modified</c>) are stored in a second file next to the cache file (<c>publicsuffixcache.dat.validators</c>)
    /// together with the SHA-256 hash of the cache file, they are only used as long as the cache file has this content.
    /// </remarks>
    public class LocalFileSystemCacheProvider : IRevalidatingCacheProvider
    {
        private const int BufferSize = 4096;
        private const string DefaultDirectoryName = "Nager.PublicSuffix";

        private const string ValidatorsFileExtension = ".validators";
        private const int MaximumValidatorsFileLength = 4096;
        private const string HashKey = "sha256";
        private const string EntityTagKey = "etag";
        private const string LastModifiedKey = "last-modified";

        //The clock of a file server can differ from the local clock
        private static readonly TimeSpan MaximumClockDifference = TimeSpan.FromMinutes(5);

        private readonly string _cacheFilePath;
        private readonly string _validatorsFilePath;
        private readonly bool _createDirectory;
        private readonly TimeSpan _timeToLive;

        /// <summary>
        /// The path of the cache file
        /// </summary>
        public string CacheFilePath { get { return this._cacheFilePath; } }

        /// <summary>
        /// The path of the file with the validators of the cache file
        /// </summary>
        internal string ValidatorsFilePath { get { return this._validatorsFilePath; } }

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

            this._createDirectory = cachePath == null;
            this._cacheFilePath = Path.Combine(cachePath ?? GetDefaultCachePath(), cacheFileName);
            this._validatorsFilePath = this._cacheFilePath + ValidatorsFileExtension;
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
        public bool IsCacheValid()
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
            //The cache file is replaced and not overwritten, a symbolic link at the path of the cache file is not followed
            using var reader = new StringReader(data ?? string.Empty);
            await this.SetAsync(reader).ConfigureAwait(false);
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
        /// <remarks>The data has no validators, the validators of the previous data are removed.</remarks>
        public Task SetAsync(
            TextReader data,
            CancellationToken cancellationToken = default)
        {
            return this.WriteAsync(data, validators: null, cancellationToken);
        }

        /// <inheritdoc/>
        /// <exception cref="ArgumentNullException"><paramref name="validators"/> is null.</exception>
        public Task SetAsync(
            TextReader data,
            CacheValidators validators,
            CancellationToken cancellationToken = default)
        {
            if (validators == null)
            {
                throw new ArgumentNullException(nameof(validators));
            }

            return this.WriteAsync(data, validators, cancellationToken);
        }

        /// <inheritdoc/>
        /// <remarks>The validators are only returned if the cache file has the content that was stored with them.</remarks>
        public async Task<CacheValidators?> GetValidatorsAsync(CancellationToken cancellationToken = default)
        {
            var storedValidators = this.ReadValidatorsFile();
            if (storedValidators == null)
            {
                return null;
            }

            string hash;
            try
            {
                hash = await ComputeHashAsync(this._cacheFilePath, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is FileNotFoundException || exception is DirectoryNotFoundException)
            {
                return null;
            }

            //Another writer has replaced the cache file, the validators belong to the previous content
            if (!string.Equals(hash, storedValidators.Value.Hash, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            return storedValidators.Value.Validators;
        }

        /// <inheritdoc/>
        /// <remarks>The time of the last change of the cache file is set to the current time, the time to live starts again.</remarks>
        /// <exception cref="ArgumentNullException"><paramref name="validators"/> is null.</exception>
        public async Task<bool> RenewAsync(
            CacheValidators validators,
            CancellationToken cancellationToken = default)
        {
            if (validators == null)
            {
                throw new ArgumentNullException(nameof(validators));
            }

            var currentValidators = await this.GetValidatorsAsync(cancellationToken).ConfigureAwait(false);
            if (!validators.Equals(currentValidators))
            {
                return false;
            }

            File.SetLastWriteTimeUtc(this._cacheFilePath, DateTime.UtcNow);

            return true;
        }

        private async Task WriteAsync(
            TextReader data,
            CacheValidators? validators,
            CancellationToken cancellationToken)
        {
            //Write into a temporary file first, an aborted download must not leave an incomplete cache file
            var temporaryFilePath = $"{this._cacheFilePath}.{Guid.NewGuid():N}.tmp";
            string? temporaryValidatorsFilePath = null;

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

                        await streamWriter.WriteAsync(buffer, 0, charsRead).ConfigureAwait(false);
                    }

                    await streamWriter.FlushAsync().ConfigureAwait(false);
                }
                finally
                {
                    ArrayPool<char>.Shared.Return(buffer);
                }

                if (validators != null)
                {
                    //The hash binds the validators to this content, they are not used for a cache file that another writer has replaced
                    var hash = await ComputeHashAsync(temporaryFilePath, cancellationToken).ConfigureAwait(false);

                    temporaryValidatorsFilePath = $"{this._validatorsFilePath}.{Guid.NewGuid():N}.tmp";
                    WriteValidatorsFile(temporaryValidatorsFilePath, hash, validators);
                }

                ReplaceFile(temporaryFilePath, this._cacheFilePath);

                if (temporaryValidatorsFilePath != null)
                {
                    ReplaceFile(temporaryValidatorsFilePath, this._validatorsFilePath);
                }
                else
                {
                    this.DeleteValidatorsFile();
                }
            }
            catch
            {
                DeleteTemporaryFile(temporaryFilePath);

                if (temporaryValidatorsFilePath != null)
                {
                    DeleteTemporaryFile(temporaryValidatorsFilePath);
                }

                throw;
            }
        }

        private static void DeleteTemporaryFile(string temporaryFilePath)
        {
            try
            {
                File.Delete(temporaryFilePath);
            }
            catch (IOException)
            {
                //The failure of the cleanup must not hide the original exception
            }
        }

        private void DeleteValidatorsFile()
        {
            try
            {
                File.Delete(this._validatorsFilePath);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                //The validators contain the hash of their cache file, they are not used for the new content anyway
            }
        }

        /// <summary>
        /// The SHA-256 hash of the file in hexadecimal notation
        /// </summary>
        private static async Task<string> ComputeHashAsync(string filePath, CancellationToken cancellationToken)
        {
            using var fileStream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);
            using var incrementalHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

            var buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
            try
            {
                int bytesRead;
                while ((bytesRead = await fileStream.ReadAsync(buffer, 0, buffer.Length, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    incrementalHash.AppendData(buffer, 0, bytesRead);
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }

            return BitConverter.ToString(incrementalHash.GetHashAndReset()).Replace("-", string.Empty).ToLowerInvariant();
        }

        /// <summary>
        /// Writes the validators with the hash of their cache file, one line per value (<c>sha256:</c>, <c>etag:</c>, <c>last-modified:</c>)
        /// </summary>
        private static void WriteValidatorsFile(string filePath, string hash, CacheValidators validators)
        {
            var content = new StringBuilder();
            content.Append(HashKey).Append(':').Append(hash).Append('\n');

            if (validators.EntityTag != null)
            {
                content.Append(EntityTagKey).Append(':').Append(validators.EntityTag).Append('\n');
            }

            if (validators.LastModified.HasValue)
            {
                content.Append(LastModifiedKey).Append(':').Append(validators.LastModified.Value.ToString("R", CultureInfo.InvariantCulture)).Append('\n');
            }

            File.WriteAllText(filePath, content.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        /// <summary>
        /// Reads the validators and the hash of the cache file they belong to
        /// </summary>
        /// <returns>null if the file does not exist or is not valid</returns>
        private (string Hash, CacheValidators Validators)? ReadValidatorsFile()
        {
            string[] lines;
            try
            {
                var fileInfo = new FileInfo(this._validatorsFilePath);
                if (!fileInfo.Exists || fileInfo.Length > MaximumValidatorsFileLength)
                {
                    return null;
                }

                lines = File.ReadAllLines(this._validatorsFilePath);
            }
            catch (Exception exception) when (exception is FileNotFoundException || exception is DirectoryNotFoundException)
            {
                return null;
            }

            string? hash = null;
            string? entityTag = null;
            DateTimeOffset? lastModified = null;

            foreach (var line in lines)
            {
                if (line.Length == 0)
                {
                    continue;
                }

                var separatorIndex = line.IndexOf(':');
                if (separatorIndex <= 0)
                {
                    return null;
                }

                var value = line.Substring(separatorIndex + 1);
                switch (line.Substring(0, separatorIndex))
                {
                    case HashKey:
                        hash = value;
                        break;

                    case EntityTagKey:
                        //The value is sent to the server, a value that is not an entity tag makes the file invalid
                        if (!CacheValidators.IsValidEntityTag(value))
                        {
                            return null;
                        }

                        entityTag = value;
                        break;

                    case LastModifiedKey:
                        if (!DateTimeOffset.TryParseExact(value, "R", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsedLastModified))
                        {
                            return null;
                        }

                        lastModified = parsedLastModified;
                        break;
                }
            }

            if (hash == null || (entityTag == null && lastModified == null))
            {
                return null;
            }

            return (hash, new CacheValidators(entityTag, lastModified));
        }

        /// <summary>
        /// Moves the temporary file to the path of the file, an existing file is replaced
        /// </summary>
        private static void ReplaceFile(string temporaryFilePath, string filePath)
        {
#if NET
            File.Move(temporaryFilePath, filePath, overwrite: true);
#else
            ReplaceCacheFile(temporaryFilePath, filePath);
#endif
        }

#if !NET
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
        }
#endif
    }
}
