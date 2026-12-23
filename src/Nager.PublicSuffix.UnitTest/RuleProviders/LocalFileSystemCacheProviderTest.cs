using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nager.PublicSuffix.RuleProviders.CacheProviders;
using Nager.PublicSuffix.UnitTest.Helpers;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Nager.PublicSuffix.UnitTest.RuleProviders
{
    [TestClass]
    public class LocalFileSystemCacheProviderTest
    {
        private const string CacheFileName = "publicsuffixcache.dat";

        private string _cachePath;

        [TestInitialize]
        public void Initialize()
        {
            //Every test uses its own directory, the default cache file in the temp directory stays untouched
            this._cachePath = Path.Combine(Path.GetTempPath(), $"nager-publicsuffix-{Guid.NewGuid():N}");
            Directory.CreateDirectory(this._cachePath);
        }

        [TestCleanup]
        public void Cleanup()
        {
            Directory.Delete(this._cachePath, recursive: true);
        }

        private void SetAgeOfCacheFile(TimeSpan age, string cacheFileName = CacheFileName)
        {
            File.SetLastWriteTimeUtc(Path.Combine(this._cachePath, cacheFileName), DateTime.UtcNow.Subtract(age));
        }

        [TestMethod]
        public async Task NoCacheFile_CacheIsNotValid()
        {
            var cacheProvider = new LocalFileSystemCacheProvider(cachePath: this._cachePath);

            Assert.IsFalse(await cacheProvider.IsCacheValidAsync());
            Assert.IsNull(await cacheProvider.GetAsync());
        }

        [TestMethod]
        public async Task SetAsync_WritesCacheFile()
        {
            var cacheProvider = new LocalFileSystemCacheProvider(cachePath: this._cachePath);

            await cacheProvider.SetAsync("com\nco.uk");

            Assert.IsTrue(File.Exists(Path.Combine(this._cachePath, CacheFileName)));
            Assert.IsTrue(await cacheProvider.IsCacheValidAsync());
            Assert.AreEqual("com\nco.uk", await cacheProvider.GetAsync());
        }

        [TestMethod]
        public async Task SetAsync_ExistingCacheFile_IsOverwritten()
        {
            var cacheProvider = new LocalFileSystemCacheProvider(cachePath: this._cachePath);

            await cacheProvider.SetAsync("first content that is longer than the second content");
            await cacheProvider.SetAsync("second content");

            Assert.AreEqual("second content", await cacheProvider.GetAsync());
        }

        [TestMethod]
        public async Task CustomCacheFileName_IsUsed()
        {
            var cacheProvider = new LocalFileSystemCacheProvider("custom.dat", this._cachePath);

            await cacheProvider.SetAsync("com");

            Assert.IsTrue(File.Exists(Path.Combine(this._cachePath, "custom.dat")));
            Assert.IsFalse(File.Exists(Path.Combine(this._cachePath, CacheFileName)));
        }

        [TestMethod]
        public async Task DefaultTimeToLive_IsOneDay()
        {
            var cacheProvider = new LocalFileSystemCacheProvider(cachePath: this._cachePath);
            await cacheProvider.SetAsync("com");

            this.SetAgeOfCacheFile(TimeSpan.FromHours(23));
            Assert.IsTrue(await cacheProvider.IsCacheValidAsync());
            Assert.AreEqual("com", await cacheProvider.GetAsync());

            this.SetAgeOfCacheFile(TimeSpan.FromHours(25));
            Assert.IsFalse(await cacheProvider.IsCacheValidAsync());
            Assert.IsNull(await cacheProvider.GetAsync());
        }

        [TestMethod]
        public async Task CustomTimeToLive_IsUsed()
        {
            var cacheProvider = new LocalFileSystemCacheProvider(cachePath: this._cachePath, cacheTimeToLive: TimeSpan.FromHours(1));
            await cacheProvider.SetAsync("com");

            this.SetAgeOfCacheFile(TimeSpan.FromMinutes(30));
            Assert.IsTrue(await cacheProvider.IsCacheValidAsync());

            this.SetAgeOfCacheFile(TimeSpan.FromMinutes(90));
            Assert.IsFalse(await cacheProvider.IsCacheValidAsync());
            Assert.IsNull(await cacheProvider.GetAsync());
        }

        [TestMethod]
        public async Task GetReaderAsync_NoCacheFile_ReturnsNull()
        {
            var cacheProvider = new LocalFileSystemCacheProvider(cachePath: this._cachePath);

            Assert.IsNull(await cacheProvider.GetReaderAsync());
        }

        [TestMethod]
        public async Task GetReaderAsync_ExpiredCache_ReturnsReader()
        {
            var cacheProvider = new LocalFileSystemCacheProvider(cachePath: this._cachePath);
            await cacheProvider.SetAsync("com");

            this.SetAgeOfCacheFile(TimeSpan.FromHours(25));
            Assert.IsFalse(await cacheProvider.IsCacheValidAsync());

            //The expiration is only checked by IsCacheValid
            using var reader = await cacheProvider.GetReaderAsync();
            Assert.IsNotNull(reader);
            Assert.AreEqual("com", await reader.ReadToEndAsync());
        }

        [TestMethod]
        public async Task SetAsync_Reader_WritesCacheFile()
        {
            var cacheProvider = new LocalFileSystemCacheProvider(cachePath: this._cachePath);

            //Larger than the internal buffer
            var data = string.Join("\n", Enumerable.Range(0, 5000).Select(i => $"rule{i}.ελ"));

            using (var source = new ChunkedStringReader(data, 1000))
            {
                await cacheProvider.SetAsync(source);
            }

            Assert.IsTrue(await cacheProvider.IsCacheValidAsync());
            Assert.AreEqual(data, await cacheProvider.GetAsync());

            using var reader = await cacheProvider.GetReaderAsync();
            Assert.IsNotNull(reader);
            Assert.AreEqual(data, await reader.ReadToEndAsync());
        }

        [TestMethod]
        public async Task SetAsync_ReaderFails_ExistingCacheFileIsKept()
        {
            var cacheProvider = new LocalFileSystemCacheProvider(cachePath: this._cachePath);
            await cacheProvider.SetAsync("com\nco.uk");

            using var source = new ChunkedStringReader(new string('x', 20000), 1000, failAtPosition: 10000);
            await Assert.ThrowsExactlyAsync<IOException>(() => cacheProvider.SetAsync(source));

            Assert.AreEqual("com\nco.uk", await cacheProvider.GetAsync());

            //No temporary file is left
            Assert.HasCount(1, Directory.GetFiles(this._cachePath));
        }

        [TestMethod]
        public async Task CanceledToken_ReadMethods_ThrowOperationCanceledException()
        {
            var cacheProvider = new LocalFileSystemCacheProvider(cachePath: this._cachePath);
            await cacheProvider.SetAsync("com\nco.uk");

            using var cancellationTokenSource = new CancellationTokenSource();
            cancellationTokenSource.Cancel();

            await Assert.ThrowsAsync<OperationCanceledException>(() => cacheProvider.IsCacheValidAsync(cancellationTokenSource.Token));
            await Assert.ThrowsAsync<OperationCanceledException>(() => cacheProvider.GetAsync(cancellationTokenSource.Token));
            await Assert.ThrowsAsync<OperationCanceledException>(() => cacheProvider.GetReaderAsync(cancellationTokenSource.Token));
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public async Task SetAsync_CanceledToken_ExistingCacheFileIsKept(bool useReader)
        {
            var cacheProvider = new LocalFileSystemCacheProvider(cachePath: this._cachePath);
            await cacheProvider.SetAsync("com\nco.uk");

            using var cancellationTokenSource = new CancellationTokenSource();
            cancellationTokenSource.Cancel();

            if (useReader)
            {
                using var source = new StringReader("com");
                await Assert.ThrowsAsync<OperationCanceledException>(() => cacheProvider.SetAsync(source, cancellationTokenSource.Token));
            }
            else
            {
                await Assert.ThrowsAsync<OperationCanceledException>(() => cacheProvider.SetAsync("com", cancellationTokenSource.Token));
            }

            Assert.AreEqual("com\nco.uk", await cacheProvider.GetAsync());

            //No temporary file is left
            Assert.HasCount(1, Directory.GetFiles(this._cachePath));
        }

        [TestMethod]
        public async Task GetReaderAsync_CacheDirectoryDoesNotExist_ReturnsNull()
        {
            var cacheProvider = new LocalFileSystemCacheProvider(cachePath: Path.Combine(this._cachePath, "missing"));

            Assert.IsNull(await cacheProvider.GetReaderAsync());
        }

        [TestMethod]
        public async Task SetAsync_Reader_CacheDirectoryDoesNotExist_ThrowsDirectoryNotFoundException()
        {
            var missingPath = Path.Combine(this._cachePath, "missing");
            var cacheProvider = new LocalFileSystemCacheProvider(cachePath: missingPath);

            //The temporary file cannot be created and its cleanup fails too, the exception reaches the caller
            using var source = new StringReader("com\nco.uk");
            await Assert.ThrowsExactlyAsync<DirectoryNotFoundException>(() => cacheProvider.SetAsync(source));

            //The cache provider does not create the directory
            Assert.IsFalse(Directory.Exists(missingPath));
            Assert.IsFalse(await cacheProvider.IsCacheValidAsync());
        }

        /// <summary>
        /// A cache file with a time stamp in the future would never expire
        /// </summary>
        [TestMethod]
        [DataRow(1)]
        [DataRow(365)]
        [DataRow(36500)]
        public async Task CacheFileFromTheFuture_CacheIsNotValid(int days)
        {
            var cacheProvider = new LocalFileSystemCacheProvider(cachePath: this._cachePath);
            await cacheProvider.SetAsync("com\nco.uk");
            Assert.IsTrue(await cacheProvider.IsCacheValidAsync());

            this.SetAgeOfCacheFile(TimeSpan.FromDays(-days));

            Assert.IsFalse(await cacheProvider.IsCacheValidAsync());
            Assert.IsNull(await cacheProvider.GetAsync());

            //The next download replaces the file
            await cacheProvider.SetAsync("com");
            Assert.IsTrue(await cacheProvider.IsCacheValidAsync());
            Assert.AreEqual("com", await cacheProvider.GetAsync());
        }

        /// <summary>
        /// The clock of a file server can differ from the local clock
        /// </summary>
        [TestMethod]
        public async Task CacheFileWithSmallClockDifference_CacheIsValid()
        {
            var cacheProvider = new LocalFileSystemCacheProvider(cachePath: this._cachePath);
            await cacheProvider.SetAsync("com\nco.uk");

            this.SetAgeOfCacheFile(TimeSpan.FromMinutes(-2));

            Assert.IsTrue(await cacheProvider.IsCacheValidAsync());
            Assert.AreEqual("com\nco.uk", await cacheProvider.GetAsync());
        }

        /// <summary>
        /// The cache file is replaced and not overwritten, a symbolic link must not lead the write to another file
        /// </summary>
        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public async Task SetAsync_CacheFileIsSymbolicLink_TargetIsNotOverwritten(bool useReader)
        {
            var targetFilePath = Path.Combine(this._cachePath, "important.txt");
            var cacheFilePath = Path.Combine(this._cachePath, CacheFileName);
            await File.WriteAllTextAsync(targetFilePath, "important data");

            try
            {
                File.CreateSymbolicLink(cacheFilePath, targetFilePath);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                Assert.Inconclusive($"A symbolic link cannot be created. {exception.Message}");
            }

            var cacheProvider = new LocalFileSystemCacheProvider(cachePath: this._cachePath);

            if (useReader)
            {
                using var source = new StringReader("com\nco.uk");
                await cacheProvider.SetAsync(source);
            }
            else
            {
                await cacheProvider.SetAsync("com\nco.uk");
            }

            Assert.AreEqual("important data", await File.ReadAllTextAsync(targetFilePath));
            Assert.IsNull(new FileInfo(cacheFilePath).LinkTarget);
            Assert.AreEqual("com\nco.uk", await cacheProvider.GetAsync());
        }

        /// <summary>
        /// A symbolic link without target at the path of the cache file is replaced, the write does not create its target
        /// </summary>
        [TestMethod]
        public async Task SetAsync_CacheFileIsSymbolicLinkWithoutTarget_LinkIsReplaced()
        {
            var targetFilePath = Path.Combine(this._cachePath, "missing.txt");
            var cacheFilePath = Path.Combine(this._cachePath, CacheFileName);

            try
            {
                File.CreateSymbolicLink(cacheFilePath, targetFilePath);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                Assert.Inconclusive($"A symbolic link cannot be created. {exception.Message}");
            }

            var cacheProvider = new LocalFileSystemCacheProvider(cachePath: this._cachePath);
            await cacheProvider.SetAsync("com\nco.uk");

            Assert.IsFalse(File.Exists(targetFilePath));
            Assert.IsNull(new FileInfo(cacheFilePath).LinkTarget);
            Assert.AreEqual("com\nco.uk", await cacheProvider.GetAsync());
        }

        [TestMethod]
        public async Task SetAsync_LeavesNoTemporaryFile()
        {
            var cacheProvider = new LocalFileSystemCacheProvider(cachePath: this._cachePath);

            await cacheProvider.SetAsync("com\nco.uk");
            await cacheProvider.SetAsync("com");

            CollectionAssert.AreEqual(new[] { Path.Combine(this._cachePath, CacheFileName) }, Directory.GetFiles(this._cachePath));
        }

        /// <summary>
        /// Two instances of an application can write the cache file at the same time, the cache file is replaced and never deleted
        /// </summary>
        [TestMethod]
        public async Task SetAsync_ConcurrentWriters_AllSucceed()
        {
            var contents = new[] { "com", "net", "org", "de" };

            for (var round = 0; round < 20; round++)
            {
                var cachePath = Path.Combine(this._cachePath, $"round{round}");
                Directory.CreateDirectory(cachePath);

                var cacheProviders = contents.Select(_ => new LocalFileSystemCacheProvider(cachePath: cachePath)).ToArray();

                await Task.WhenAll(cacheProviders.Select((cacheProvider, index) => Task.Run(() => cacheProvider.SetAsync(contents[index]))));

                CollectionAssert.AreEqual(new[] { Path.Combine(cachePath, CacheFileName) }, Directory.GetFiles(cachePath));
                CollectionAssert.Contains(contents, await cacheProviders[0].GetAsync());
            }
        }

        [TestMethod]
        public async Task SetAsync_CacheDirectoryDoesNotExist_ThrowsDirectoryNotFoundException()
        {
            var missingPath = Path.Combine(this._cachePath, "missing");
            var cacheProvider = new LocalFileSystemCacheProvider(cachePath: missingPath);

            await Assert.ThrowsExactlyAsync<DirectoryNotFoundException>(() => cacheProvider.SetAsync("com\nco.uk"));

            Assert.IsFalse(Directory.Exists(missingPath));
        }

        [TestMethod]
        public void CacheFilePath_CustomCachePath_IsUsed()
        {
            Assert.AreEqual(Path.Combine(this._cachePath, CacheFileName), new LocalFileSystemCacheProvider(cachePath: this._cachePath).CacheFilePath);
            Assert.AreEqual(Path.Combine(this._cachePath, "custom.dat"), new LocalFileSystemCacheProvider("custom.dat", this._cachePath).CacheFilePath);
        }

        /// <summary>
        /// The temp directory is shared with other users on some systems, everyone who can write the cache file controls the rules.
        /// The cache is stored in the directory of the operating system for caches of the user.
        /// </summary>
        [TestMethod]
        public void CacheFilePath_Default_IsInCacheDirectoryOfUser()
        {
            var homePath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile, Environment.SpecialFolderOption.DoNotVerify);
            var xdgCacheHome = Environment.GetEnvironmentVariable("XDG_CACHE_HOME");

            string cacheHomePath;
            if (OperatingSystem.IsWindows())
            {
                cacheHomePath = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify);
            }
            else if (OperatingSystem.IsMacOS())
            {
                cacheHomePath = Path.Combine(homePath, "Library", "Caches");
            }
            else
            {
                cacheHomePath = !string.IsNullOrEmpty(xdgCacheHome) && Path.IsPathRooted(xdgCacheHome) ? xdgCacheHome : Path.Combine(homePath, ".cache");
            }

            if (string.IsNullOrEmpty(homePath))
            {
                Assert.Inconclusive("The user has no home directory");
            }

            var cacheProvider = new LocalFileSystemCacheProvider();

            Assert.AreEqual(Path.Combine(cacheHomePath, "Nager.PublicSuffix", CacheFileName), cacheProvider.CacheFilePath);
            Assert.DoesNotStartWith(Path.GetTempPath(), cacheProvider.CacheFilePath);
        }

        //Windows uses the local application data, macOS ~/Library/Caches and every other system the XDG Base Directory Specification
        [DataRow(true, false, "/appdata", "/home/user", "/xdg/cache", "/appdata")]
        [DataRow(true, false, "", "/home/user", "/xdg/cache", null)]
        [DataRow(false, true, "/appdata", "/Users/user", "/xdg/cache", "/Users/user/Library/Caches")]
        [DataRow(false, true, "/appdata", "", "/xdg/cache", null)]
        [DataRow(false, false, "/appdata", "/home/user", "/xdg/cache", "/xdg/cache")]
        [DataRow(false, false, "/appdata", "/home/user", null, "/home/user/.cache")]
        [DataRow(false, false, "/appdata", "/home/user", "", "/home/user/.cache")]
        [DataRow(false, false, "/appdata", "/home/user", "relative/cache", "/home/user/.cache")]
        [DataRow(false, false, "/appdata", "", "/xdg/cache", "/xdg/cache")]
        [DataRow(false, false, "/appdata", "", "relative/cache", null)]
        [DataRow(false, false, "/appdata", null, null, null)]
        //A relative home directory would make the cache depend on the current directory
        [DataRow(true, false, "appdata", "/home/user", "/xdg/cache", null)]
        [DataRow(false, true, "/appdata", "relhome", "/xdg/cache", null)]
        [DataRow(false, false, "/appdata", "relhome", null, null)]
        [DataRow(false, false, "/appdata", "relhome", "relative/cache", null)]
        [DataRow(false, false, "/appdata", "relhome", "/xdg/cache", "/xdg/cache")]
        [TestMethod]
        public void GetDefaultCacheDirectory_ReturnsCacheDirectoryOfOperatingSystem(
            bool isWindows,
            bool isMacOS,
            string localApplicationDataPath,
            string homePath,
            string xdgCacheHome,
            string expectedCacheHomePath)
        {
            var directoryPath = LocalFileSystemCacheProvider.GetDefaultCacheDirectory(isWindows, isMacOS, localApplicationDataPath, homePath, xdgCacheHome);

            //The temp directory is never used, also not without a directory of the user
            //The paths are compared with slashes, Path.Combine uses a backslash on Windows
            var expectedDirectoryPath = expectedCacheHomePath is null ? null : $"{expectedCacheHomePath}/Nager.PublicSuffix";
            Assert.AreEqual(expectedDirectoryPath, directoryPath?.Replace(Path.DirectorySeparatorChar, '/'));
        }

        /// <summary>
        /// An account without home directory has no directory for the cache, the temp directory is not used instead
        /// </summary>
        [TestMethod]
        public async Task NoDirectoryOfUser_CacheIsNotUsed()
        {
            var cacheProvider = new LocalFileSystemCacheProvider(CacheFileName, directoryPath: null, createDirectory: true, cacheTimeToLive: null);

            Assert.AreEqual(string.Empty, cacheProvider.CacheFilePath);
            Assert.IsFalse(await cacheProvider.IsCacheValidAsync());
            Assert.IsNull(await cacheProvider.GetAsync());
            Assert.IsNull(await cacheProvider.GetReaderAsync());

            //Like a directory that is not writable, the CachedHttpRuleProvider logs a warning and loads the rules without the cache
            var exception = await Assert.ThrowsExactlyAsync<IOException>(() => cacheProvider.SetAsync("com\nco.uk"));
            Assert.Contains("cachePath", exception.Message);

            using var source = new StringReader("com");
            await Assert.ThrowsExactlyAsync<IOException>(() => cacheProvider.SetAsync(source));

            Assert.IsFalse(await cacheProvider.IsCacheValidAsync());
        }

        /// <summary>
        /// A relative home directory (<c>HOME=relhome</c>) would make the cache depend on the current directory, the cache is not used
        /// </summary>
        [TestMethod]
        public async Task CacheFilePath_RelativeHomeDirectory_CacheIsNotUsed()
        {
            if (!OperatingSystem.IsLinux())
            {
                Assert.Inconclusive("The home directory can only be redirected on Linux");
                return;
            }

            const string relativeHomePath = "relhome";

            var homePath = Environment.GetEnvironmentVariable("HOME");
            var xdgCacheHome = Environment.GetEnvironmentVariable("XDG_CACHE_HOME");
            Environment.SetEnvironmentVariable("HOME", relativeHomePath);
            Environment.SetEnvironmentVariable("XDG_CACHE_HOME", null);

            try
            {
                var cacheProvider = new LocalFileSystemCacheProvider();

                Assert.AreEqual(string.Empty, cacheProvider.CacheFilePath);
                await Assert.ThrowsExactlyAsync<IOException>(() => cacheProvider.SetAsync("com\nco.uk"));
                Assert.IsFalse(Directory.Exists(relativeHomePath));
            }
            finally
            {
                Environment.SetEnvironmentVariable("HOME", homePath);
                Environment.SetEnvironmentVariable("XDG_CACHE_HOME", xdgCacheHome);
            }
        }

        [TestMethod]
        public async Task SetAsync_DefaultCachePath_CreatesDirectory()
        {
            if (!OperatingSystem.IsLinux())
            {
                Assert.Inconclusive("The cache directory can only be redirected on Linux");
                return;
            }

            const string environmentVariableName = "XDG_CACHE_HOME";

            var cacheHomePath = Path.Combine(this._cachePath, "cache");
            var environmentVariableValue = Environment.GetEnvironmentVariable(environmentVariableName);
            Environment.SetEnvironmentVariable(environmentVariableName, cacheHomePath);

            try
            {
                var cacheProvider = new LocalFileSystemCacheProvider();
                var cacheDirectoryPath = Path.Combine(cacheHomePath, "Nager.PublicSuffix");

                Assert.AreEqual(Path.Combine(cacheDirectoryPath, CacheFileName), cacheProvider.CacheFilePath);

                //The directory is created with the first cache file
                Assert.IsFalse(Directory.Exists(cacheHomePath));
                Assert.IsFalse(await cacheProvider.IsCacheValidAsync());
                Assert.IsNull(await cacheProvider.GetAsync());
                Assert.IsNull(await cacheProvider.GetReaderAsync());
                Assert.IsFalse(Directory.Exists(cacheHomePath));

                await cacheProvider.SetAsync("com\nco.uk");

                Assert.IsTrue(await cacheProvider.IsCacheValidAsync());
                Assert.AreEqual("com\nco.uk", await cacheProvider.GetAsync());
                CollectionAssert.AreEqual(new[] { cacheProvider.CacheFilePath }, Directory.GetFiles(cacheDirectoryPath));

                //Only the user can access the directory
                Assert.AreEqual(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(cacheDirectoryPath));

                using var source = new StringReader("com");
                await cacheProvider.SetAsync(source);
                Assert.AreEqual("com", await cacheProvider.GetAsync());
            }
            finally
            {
                Environment.SetEnvironmentVariable(environmentVariableName, environmentVariableValue);
            }
        }
    }
}
