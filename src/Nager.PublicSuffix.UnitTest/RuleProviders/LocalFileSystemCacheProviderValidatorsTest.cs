using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nager.PublicSuffix.RuleProviders.CacheProviders;
using Nager.PublicSuffix.UnitTest.Helpers;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Nager.PublicSuffix.UnitTest.RuleProviders
{
    /// <summary>
    /// The validators (ETag, Last-Modified) that the <see cref="LocalFileSystemCacheProvider"/> stores next to the cache file
    /// </summary>
    [TestClass]
    public class LocalFileSystemCacheProviderValidatorsTest
    {
        private const string CacheFileName = "publicsuffixcache.dat";
        private const string RuleData = "com\nuk\nco.uk\n";

        private static readonly CacheValidators Validators = new CacheValidators("\"0f1b48ee\"", new DateTimeOffset(2026, 12, 8, 20, 45, 14, TimeSpan.Zero));

        private string _cachePath;

        [TestInitialize]
        public void Initialize()
        {
            //Every test uses its own directory, the default cache file stays untouched
            this._cachePath = Path.Combine(Path.GetTempPath(), $"nager-publicsuffix-{Guid.NewGuid():N}");
            Directory.CreateDirectory(this._cachePath);
        }

        [TestCleanup]
        public void Cleanup()
        {
            Directory.Delete(this._cachePath, recursive: true);
        }

        private LocalFileSystemCacheProvider CreateCacheProvider()
        {
            return new LocalFileSystemCacheProvider(cachePath: this._cachePath);
        }

        private void SetAgeOfCacheFile(TimeSpan age)
        {
            File.SetLastWriteTimeUtc(Path.Combine(this._cachePath, CacheFileName), DateTime.UtcNow.Subtract(age));
        }

        [TestMethod]
        [DataRow("\"0f1b48ee\"", true)]
        [DataRow("W/\"0f1b48ee\"", true)]
        [DataRow("\"0f1b48ee\"", false)]
        [DataRow(null, true)]
        public async Task SetAsyncWithValidators_GetValidatorsAsync_ReturnsValidators(string entityTag, bool withLastModified)
        {
            var validators = new CacheValidators(entityTag, withLastModified ? new DateTimeOffset(2026, 12, 8, 20, 45, 14, TimeSpan.Zero) : null);
            var cacheProvider = this.CreateCacheProvider();

            await cacheProvider.SetAsync(new StringReader(RuleData), validators);

            Assert.AreEqual(validators, await cacheProvider.GetValidatorsAsync());
            Assert.AreEqual(RuleData, await cacheProvider.GetAsync());

            //A second instance reads the validators of the file
            Assert.AreEqual(validators, await this.CreateCacheProvider().GetValidatorsAsync());
        }

        [TestMethod]
        public async Task GetValidatorsAsync_NoCacheFile_ReturnsNull()
        {
            Assert.IsNull(await this.CreateCacheProvider().GetValidatorsAsync());
            Assert.IsNull(await new LocalFileSystemCacheProvider(cachePath: Path.Combine(this._cachePath, "missing")).GetValidatorsAsync());
        }

        [TestMethod]
        public async Task GetValidatorsAsync_CacheFileWithoutValidators_ReturnsNull()
        {
            var cacheProvider = this.CreateCacheProvider();
            await cacheProvider.SetAsync(RuleData);

            Assert.IsNull(await cacheProvider.GetValidatorsAsync());
        }

        /// <summary>
        /// The validators of an older cache file must not be sent for new data, the server would confirm data that is not in the cache
        /// </summary>
        [TestMethod]
        [DataRow("string")]
        [DataRow("reader")]
        public async Task SetAsyncWithoutValidators_AfterValidators_ValidatorsAreRemoved(string setMethod)
        {
            var cacheProvider = this.CreateCacheProvider();
            await cacheProvider.SetAsync(new StringReader(RuleData), Validators);

            if (setMethod == "string")
            {
                await cacheProvider.SetAsync("com\nnet\n");
            }
            else
            {
                await cacheProvider.SetAsync(new StringReader("com\nnet\n"));
            }

            Assert.IsNull(await cacheProvider.GetValidatorsAsync());
            Assert.IsFalse(File.Exists(cacheProvider.ValidatorsFilePath));
        }

        /// <summary>
        /// Another writer (an older version of the library, a second application) replaces the cache file and leaves the validators file
        /// </summary>
        [TestMethod]
        public async Task GetValidatorsAsync_CacheFileReplacedByOtherWriter_ReturnsNull()
        {
            var cacheProvider = this.CreateCacheProvider();
            await cacheProvider.SetAsync(new StringReader(RuleData), Validators);

            File.WriteAllText(cacheProvider.CacheFilePath, "com\nnet\n");

            Assert.IsTrue(File.Exists(cacheProvider.ValidatorsFilePath));
            Assert.IsNull(await cacheProvider.GetValidatorsAsync());
            Assert.IsFalse(await cacheProvider.RenewAsync(Validators));
        }

        [TestMethod]
        [DataRow("")]
        [DataRow("not a validators file")]
        [DataRow("sha256:00\netag:\"0f1b48ee\"\n")]
        [DataRow("etag:\"0f1b48ee\"\n")]
        [DataRow("sha256:{hash}\n")]
        [DataRow("sha256:{hash}\netag:0f1b48ee\n")]
        [DataRow("sha256:{hash}\nlast-modified:yesterday\n")]
        public async Task GetValidatorsAsync_InvalidValidatorsFile_ReturnsNull(string content)
        {
            var cacheProvider = this.CreateCacheProvider();
            await cacheProvider.SetAsync(new StringReader(RuleData), Validators);

            //The hash of the cache file, so only the other values make the file invalid
            var hash = File.ReadAllLines(cacheProvider.ValidatorsFilePath).Single(line => line.StartsWith("sha256:")).Substring(7);
            File.WriteAllText(cacheProvider.ValidatorsFilePath, content.Replace("{hash}", hash));

            Assert.IsNull(await cacheProvider.GetValidatorsAsync());
        }

        [TestMethod]
        public async Task GetValidatorsAsync_ValidatorsFileTooLarge_ReturnsNull()
        {
            var cacheProvider = this.CreateCacheProvider();
            await cacheProvider.SetAsync(new StringReader(RuleData), Validators);

            File.AppendAllText(cacheProvider.ValidatorsFilePath, new string('\n', 5000));

            Assert.IsNull(await cacheProvider.GetValidatorsAsync());
        }

        [TestMethod]
        public async Task RenewAsync_ExpiredCache_CacheIsValidAgain()
        {
            var cacheProvider = this.CreateCacheProvider();
            await cacheProvider.SetAsync(new StringReader(RuleData), Validators);
            this.SetAgeOfCacheFile(TimeSpan.FromDays(2));

            Assert.IsFalse(cacheProvider.IsCacheValid());

            Assert.IsTrue(await cacheProvider.RenewAsync(Validators));

            Assert.IsTrue(cacheProvider.IsCacheValid());
            Assert.AreEqual(RuleData, await cacheProvider.GetAsync());
            Assert.AreEqual(Validators, await cacheProvider.GetValidatorsAsync());
        }

        [TestMethod]
        public async Task RenewAsync_OtherValidators_CacheStaysExpired()
        {
            var cacheProvider = this.CreateCacheProvider();
            await cacheProvider.SetAsync(new StringReader(RuleData), Validators);
            this.SetAgeOfCacheFile(TimeSpan.FromDays(2));

            Assert.IsFalse(await cacheProvider.RenewAsync(new CacheValidators("\"other\"", Validators.LastModified)));

            Assert.IsFalse(cacheProvider.IsCacheValid());
        }

        [TestMethod]
        public async Task RenewAsync_NoCacheFile_ReturnsFalse()
        {
            Assert.IsFalse(await this.CreateCacheProvider().RenewAsync(Validators));
        }

        /// <summary>
        /// A failed download keeps the previous data and its validators, no temporary file is left
        /// </summary>
        [TestMethod]
        public async Task SetAsyncWithValidators_ReaderFails_PreviousDataAndValidatorsAreKept()
        {
            var cacheProvider = this.CreateCacheProvider();
            await cacheProvider.SetAsync(new StringReader(RuleData), Validators);

            using var source = new ChunkedStringReader(new string('x', 20000), 1000, failAtPosition: 10000);
            await Assert.ThrowsExactlyAsync<IOException>(() => cacheProvider.SetAsync(source, new CacheValidators("\"new\"", null)));

            Assert.AreEqual(RuleData, await cacheProvider.GetAsync());
            Assert.AreEqual(Validators, await cacheProvider.GetValidatorsAsync());

            CollectionAssert.AreEquivalent(new[] { cacheProvider.CacheFilePath, cacheProvider.ValidatorsFilePath }, Directory.GetFiles(this._cachePath));
        }

        [TestMethod]
        public async Task SetAsyncWithValidators_ExistingFiles_AreReplaced()
        {
            var cacheProvider = this.CreateCacheProvider();
            await cacheProvider.SetAsync(new StringReader(RuleData), Validators);

            var newValidators = new CacheValidators("\"new\"", null);
            await cacheProvider.SetAsync(new StringReader("com\nnet\n"), newValidators);

            Assert.AreEqual("com\nnet\n", await cacheProvider.GetAsync());
            Assert.AreEqual(newValidators, await cacheProvider.GetValidatorsAsync());

            //No temporary file is left
            CollectionAssert.AreEquivalent(new[] { cacheProvider.CacheFilePath, cacheProvider.ValidatorsFilePath }, Directory.GetFiles(this._cachePath));
        }

        [TestMethod]
        public async Task SetAsyncWithValidators_WithoutValidators_ThrowsArgumentNullException()
        {
            var cacheProvider = this.CreateCacheProvider();

            await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => cacheProvider.SetAsync(new StringReader(RuleData), (CacheValidators)null));
            await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => cacheProvider.RenewAsync(null));
        }

        /// <summary>
        /// The validators file is only writable for the user, like the cache file
        /// </summary>
        [TestMethod]
        public async Task SetAsyncWithValidators_ValidatorsFile_HasPermissionsOfCacheFile()
        {
            if (OperatingSystem.IsWindows())
            {
                Assert.Inconclusive("The permissions are checked on Linux and macOS");
                return;
            }

            var cacheProvider = this.CreateCacheProvider();
            await cacheProvider.SetAsync(new StringReader(RuleData), Validators);

            var validatorsFileMode = File.GetUnixFileMode(cacheProvider.ValidatorsFilePath);

            Assert.AreEqual(File.GetUnixFileMode(cacheProvider.CacheFilePath), validatorsFileMode);
            Assert.AreEqual(UnixFileMode.None, validatorsFileMode & (UnixFileMode.GroupWrite | UnixFileMode.OtherWrite));
        }

        [TestMethod]
        [DataRow("0f1b48ee")]
        [DataRow("\"0f1b48ee")]
        [DataRow("\"0f1b48ee\"\r\nX-Header: value")]
        [DataRow("")]
        public void CacheValidators_InvalidEntityTag_ThrowsArgumentException(string entityTag)
        {
            Assert.ThrowsExactly<ArgumentException>(() => new CacheValidators(entityTag, null));
        }

        [TestMethod]
        public void CacheValidators_WithoutValues_ThrowsArgumentException()
        {
            Assert.ThrowsExactly<ArgumentException>(() => new CacheValidators(null, null));
        }

        [TestMethod]
        public void CacheValidators_LastModifiedWithFractionOfSecond_IsTruncatedToSeconds()
        {
            var validators = new CacheValidators(null, new DateTimeOffset(2026, 12, 8, 21, 45, 14, 999, TimeSpan.FromHours(1)));

            Assert.AreEqual(new DateTimeOffset(2026, 12, 8, 20, 45, 14, TimeSpan.Zero), validators.LastModified);
            Assert.AreEqual(TimeSpan.Zero, validators.LastModified.Value.Offset);
        }
    }
}
