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
        /// The temp directory is shared with other users on some systems, everyone who can write the cache file controls the rules
        /// </summary>
        [TestMethod]
        public void CacheFilePath_Default_IsInDirectoryOfUser()
        {
            var applicationDataPath = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify);
            if (string.IsNullOrEmpty(applicationDataPath))
            {
                Assert.Inconclusive("The user has no directory for application data");
            }

            var cacheProvider = new LocalFileSystemCacheProvider();

            Assert.AreEqual(Path.Combine(applicationDataPath, "Nager.PublicSuffix", CacheFileName), cacheProvider.CacheFilePath);
            Assert.DoesNotStartWith(Path.GetTempPath(), cacheProvider.CacheFilePath);
        }

        [TestMethod]
        public async Task SetAsync_DefaultCachePath_CreatesDirectory()
        {
            if (!OperatingSystem.IsLinux())
            {
                Assert.Inconclusive("The directory for application data can only be redirected on Linux");
                return;
            }

            const string environmentVariableName = "XDG_DATA_HOME";

            var applicationDataPath = Path.Combine(this._cachePath, "data");
            var environmentVariableValue = Environment.GetEnvironmentVariable(environmentVariableName);
            Environment.SetEnvironmentVariable(environmentVariableName, applicationDataPath);

            try
            {
                var cacheProvider = new LocalFileSystemCacheProvider();
                var cacheDirectoryPath = Path.Combine(applicationDataPath, "Nager.PublicSuffix");

                Assert.AreEqual(Path.Combine(cacheDirectoryPath, CacheFileName), cacheProvider.CacheFilePath);

                //The directory is created with the first cache file
                Assert.IsFalse(Directory.Exists(applicationDataPath));
                Assert.IsFalse(await cacheProvider.IsCacheValidAsync());
                Assert.IsNull(await cacheProvider.GetAsync());
                Assert.IsNull(await cacheProvider.GetReaderAsync());
                Assert.IsFalse(Directory.Exists(applicationDataPath));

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
