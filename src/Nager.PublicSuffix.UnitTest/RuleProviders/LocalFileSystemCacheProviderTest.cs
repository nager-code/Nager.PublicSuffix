using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nager.PublicSuffix.RuleProviders.CacheProviders;
using Nager.PublicSuffix.UnitTest.Helpers;
using System;
using System.IO;
using System.Linq;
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

            Assert.IsFalse(cacheProvider.IsCacheValid());
            Assert.IsNull(await cacheProvider.GetAsync());
        }

        [TestMethod]
        public async Task SetAsync_WritesCacheFile()
        {
            var cacheProvider = new LocalFileSystemCacheProvider(cachePath: this._cachePath);

            await cacheProvider.SetAsync("com\nco.uk");

            Assert.IsTrue(File.Exists(Path.Combine(this._cachePath, CacheFileName)));
            Assert.IsTrue(cacheProvider.IsCacheValid());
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
            Assert.IsTrue(cacheProvider.IsCacheValid());
            Assert.AreEqual("com", await cacheProvider.GetAsync());

            this.SetAgeOfCacheFile(TimeSpan.FromHours(25));
            Assert.IsFalse(cacheProvider.IsCacheValid());
            Assert.IsNull(await cacheProvider.GetAsync());
        }

        [TestMethod]
        public async Task CustomTimeToLive_IsUsed()
        {
            var cacheProvider = new LocalFileSystemCacheProvider(cachePath: this._cachePath, cacheTimeToLive: TimeSpan.FromHours(1));
            await cacheProvider.SetAsync("com");

            this.SetAgeOfCacheFile(TimeSpan.FromMinutes(30));
            Assert.IsTrue(cacheProvider.IsCacheValid());

            this.SetAgeOfCacheFile(TimeSpan.FromMinutes(90));
            Assert.IsFalse(cacheProvider.IsCacheValid());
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
            Assert.IsFalse(cacheProvider.IsCacheValid());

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

            Assert.IsTrue(cacheProvider.IsCacheValid());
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
            Assert.IsFalse(cacheProvider.IsCacheValid());
        }
    }
}
