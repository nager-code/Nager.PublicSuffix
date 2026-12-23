using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Nager.PublicSuffix.Exceptions;
using Nager.PublicSuffix.Extensions;
using Nager.PublicSuffix.Models;
using Nager.PublicSuffix.RuleParsers;
using Nager.PublicSuffix.RuleProviders.CacheProviders;
using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Nager.PublicSuffix.RuleProviders
{
    /// <summary>
    /// CachedHttp RuleProvider
    /// </summary>
    public sealed class CachedHttpRuleProvider : BaseRuleProvider
    {
        private readonly string _dataFileUrl;
        private readonly ILogger<CachedHttpRuleProvider> _logger;
        private readonly ICacheProvider _cacheProvider;
        private readonly HttpClient _httpClient;
        private readonly TldRuleDivisionFilter _tldRuleDivisionFilter;
        private readonly BuildCoordinator _buildCoordinator = new();

        /// <summary>
        /// Returns the cache provider
        /// </summary>
        public ICacheProvider CacheProvider { get { return this._cacheProvider; } }

        /// <summary>
        /// CachedHttp RuleProvider<br/>
        /// Loads the public suffix definition file from the official website and use a local cache for quicker initialization
        /// </summary>
        /// <remarks>It is possible to overwrite the url via configuration parameters <c>Nager:PublicSuffix:DataUrl</c></remarks>
        /// <param name="logger"></param>
        /// <param name="configuration"></param>
        /// <param name="cacheProvider"></param>
        /// <param name="httpClient"></param>
        /// <param name="tldRuleDivisionFilter"></param>
        /// <exception cref="ArgumentNullException"><paramref name="logger"/>, <paramref name="cacheProvider"/> or <paramref name="httpClient"/> is null.</exception>
        [ActivatorUtilitiesConstructor]
        public CachedHttpRuleProvider(
            ILogger<CachedHttpRuleProvider> logger,
            IConfiguration configuration,
            ICacheProvider cacheProvider,
            HttpClient httpClient,
            TldRuleDivisionFilter tldRuleDivisionFilter = TldRuleDivisionFilter.All)
        {
            this._logger = logger ?? throw new ArgumentNullException(nameof(logger));
            this._cacheProvider = cacheProvider ?? throw new ArgumentNullException(nameof(cacheProvider));
            this._httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));

            this._dataFileUrl = base.GetDataUrl(configuration);
            this._tldRuleDivisionFilter = base.GetTldRuleDivisionFilter(configuration, tldRuleDivisionFilter);
        }

        /// <summary>
        /// CachedHttp RuleProvider<br/>
        /// Loads the public suffix definition file from the official website and use a local cache for quicker initialization
        /// </summary>
        /// <remarks>It is possible to overwrite the url via configuration parameters <c>Nager:PublicSuffix:DataUrl</c></remarks>
        /// <param name="cacheProvider"></param>
        /// <param name="httpClient"></param>
        /// <param name="configuration"></param>
        /// <param name="logger"></param>
        /// <param name="tldRuleDivisionFilter"></param>
        /// <exception cref="ArgumentNullException"><paramref name="cacheProvider"/> or <paramref name="httpClient"/> is null.</exception>
        public CachedHttpRuleProvider(
            ICacheProvider cacheProvider,
            HttpClient httpClient,
            IConfiguration? configuration = default,
            ILogger<CachedHttpRuleProvider>? logger = default,
            TldRuleDivisionFilter tldRuleDivisionFilter = TldRuleDivisionFilter.All)
        {
            this._cacheProvider = cacheProvider ?? throw new ArgumentNullException(nameof(cacheProvider));
            this._httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
            this._logger = logger ?? new NullLogger<CachedHttpRuleProvider>();

            this._dataFileUrl = base.GetDataUrl(configuration);
            this._tldRuleDivisionFilter = base.GetTldRuleDivisionFilter(configuration, tldRuleDivisionFilter);
        }

        /// <inheritdoc/>
        /// <remarks>
        /// The downloaded data is validated before it is stored in the cache, data without a rule or with an invalid rule
        /// (for example a html error page) never replaces the content of the cache.
        /// If the content of a valid cache cannot be used, the data is downloaded again.
        /// <para>
        /// If the download fails and no rules are loaded yet, the expired data of the cache is used and a warning is logged,
        /// an outdated list is better than no list. This requires a cache provider that returns its expired data
        /// (<see cref="IStreamingCacheProvider.GetReaderAsync"/>, for example the <see cref="LocalFileSystemCacheProvider"/>).
        /// The expired data is not used if <paramref name="ignoreCache"/> is <c>true</c> or if rules of a previous call are available,
        /// in both cases the failure of the download is reported with a <see cref="RuleLoadException"/>.
        /// </para>
        /// <para>
        /// <paramref name="cancellationToken"/> is passed to every method of the cache provider,
        /// a cancellation while the cache is read ends with an <see cref="OperationCanceledException"/> and does not start a download.
        /// </para>
        /// <para>
        /// A call while another call loads the rules does not start a second download or read the cache a second time.
        /// It waits for the running call and gets its result: the new rules or the exception of the running call.
        /// A call with <paramref name="ignoreCache"/> <c>true</c> only uses the result of a running call that also ignores the cache,
        /// after a running call that may use the cache it downloads the list itself.
        /// A cancellation of the running call is not a result, the waiting call loads the rules itself in this case.
        /// </para>
        /// </remarks>
        public override Task BuildAsync(
            bool ignoreCache = false,
            CancellationToken cancellationToken = default)
        {
            //With ignoreCache the caller wants a new download, a running call without ignoreCache can use the cache
            return this._buildCoordinator.RunAsync(() => this.LoadAsync(ignoreCache, cancellationToken), loadsNewData: ignoreCache, this._logger, cancellationToken);
        }

        private async Task LoadAsync(
            bool ignoreCache,
            CancellationToken cancellationToken)
        {
            var cacheIsUnusable = false;

            if (ignoreCache == false && await this._cacheProvider.IsCacheValidAsync(cancellationToken).ConfigureAwait(false))
            {
                RuleProviderLog.UsingCache(this._logger);

                if (await this.TryBuildFromCacheAsync(cancellationToken).ConfigureAwait(false))
                {
                    return;
                }

                cacheIsUnusable = true;
                RuleProviderLog.CacheUnusable(this._logger);
            }

            RuleProviderLog.DownloadStarted(this._logger, this._dataFileUrl);

            try
            {
                await this.BuildFromUrlAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                //A cancellation by the caller is not a failure of the download
                throw;
            }
            catch (Exception exception)
            {
                var useExpiredCache = ignoreCache == false && cacheIsUnusable == false && base.GetDomainDataStructure() is null;
                if (useExpiredCache && await this.TryBuildFromExpiredCacheAsync(cancellationToken).ConfigureAwait(false))
                {
                    RuleProviderLog.ExpiredCacheUsed(this._logger, this._dataFileUrl, exception);

                    return;
                }

                RuleProviderLog.DownloadFailed(this._logger, this._dataFileUrl, exception);

                if (exception is RuleLoadException)
                {
                    throw;
                }

                throw new RuleLoadException($"Cannot load file from {this._dataFileUrl}. {exception.Message}", exception);
            }
        }

        /// <summary>
        /// Build the rules with the expired data of the cache, after the download has failed
        /// </summary>
        /// <returns><c>false</c> if the cache has no usable data, the failure of the download is reported in this case</returns>
        private async Task<bool> TryBuildFromExpiredCacheAsync(CancellationToken cancellationToken)
        {
            try
            {
                return await this.TryBuildFromCacheAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                //A failure of the cache provider must not hide the failure of the download
                RuleProviderLog.ExpiredCacheReadFailed(this._logger, exception);

                return false;
            }
        }

        /// <summary>
        /// Build the rules with the data of the cache
        /// </summary>
        /// <returns><c>false</c> if the cache has no data or the data is not a valid public suffix list</returns>
        private async Task<bool> TryBuildFromCacheAsync(CancellationToken cancellationToken)
        {
            try
            {
                if (this._cacheProvider is IStreamingCacheProvider streamingCacheProvider)
                {
                    //The rules are parsed directly from the cache, the public suffix list is never completely in memory
                    using var cacheReader = await streamingCacheProvider.GetReaderAsync(cancellationToken).ConfigureAwait(false);
                    if (cacheReader is null)
                    {
                        return false;
                    }

                    return await base.CreateDomainDataStructureAsync(cacheReader, this._tldRuleDivisionFilter, cancellationToken).ConfigureAwait(false);
                }

                var ruleData = await this._cacheProvider.GetAsync(cancellationToken).ConfigureAwait(false);
                if (string.IsNullOrEmpty(ruleData))
                {
                    return false;
                }

                using var reader = new StringReader(ruleData!);

                return await base.CreateDomainDataStructureAsync(reader, this._tldRuleDivisionFilter, cancellationToken).ConfigureAwait(false);
            }
            //An OperationCanceledException is not caught, a canceled read of the cache must not start a download
            catch (Exception exception) when (exception is RuleLoadException or IOException or UnauthorizedAccessException)
            {
                RuleProviderLog.CacheReadFailed(this._logger, exception);

                return false;
            }
        }

        /// <summary>
        /// Build the rules with the data of the url and store the data in the cache
        /// </summary>
        private async Task BuildFromUrlAsync(CancellationToken cancellationToken)
        {
            //The timeout of the HttpClient ends with the headers of the response, the timeout is applied to the complete download
            using var downloadTimeout = new DownloadTimeout(this._httpClient, cancellationToken);

            try
            {
                using var response = await this._httpClient.GetAsync(this._dataFileUrl, HttpCompletionOption.ResponseHeadersRead, downloadTimeout.Token).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    throw new RuleLoadException($"Cannot load file from {this._dataFileUrl} StatusCode:{(int)response.StatusCode}");
                }

                using var pendingReadRegistration = downloadTimeout.EndPendingReadsOnCancellation(response);

                if (this._cacheProvider is IStreamingCacheProvider streamingCacheProvider)
                {
                    await this.BuildFromResponseAsync(response, streamingCacheProvider, downloadTimeout.Token).ConfigureAwait(false);
                    return;
                }

#if NET
                var ruleData = await response.Content.ReadAsStringAsync(downloadTimeout.Token).ConfigureAwait(false);
#else
                var ruleData = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
#endif

                //Validate the data before it is stored in the cache
                using var reader = new StringReader(ruleData);
                if (!await base.CreateDomainDataStructureAsync(reader, this._tldRuleDivisionFilter, downloadTimeout.Token).ConfigureAwait(false))
                {
                    throw new RuleLoadException($"The data from {this._dataFileUrl} does not contain a rule");
                }

                try
                {
                    //The download is complete, the timeout of the download does not apply to the cache
                    await this._cacheProvider.SetAsync(ruleData, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    //The rules are loaded, a failure of the cache must not make them unusable
                    RuleProviderLog.CacheWriteFailed(this._logger, exception);
                }
            }
            catch (Exception exception) when (downloadTimeout.HasElapsed)
            {
                throw downloadTimeout.CreateException(this._dataFileUrl, exception);
            }
            catch (Exception exception) when (cancellationToken.IsCancellationRequested && exception is not OperationCanceledException)
            {
                //A pending read that is ended by the disposal of the response does not fail with an OperationCanceledException
                throw new OperationCanceledException("The download was canceled", exception, cancellationToken);
            }
        }

        /// <summary>
        /// The rules are parsed while the response is written into the cache, the public suffix list is never completely in memory.
        /// The cache provider receives an exception instead of the end of the data if the data is not valid.
        /// </summary>
        private async Task BuildFromResponseAsync(
            HttpResponseMessage response,
            IStreamingCacheProvider cacheProvider,
            CancellationToken cancellationToken)
        {
            var domainDataStructure = new DomainDataStructure("*", new TldRule("*"));

            using var ruleParser = new TldRuleStreamParser(this._tldRuleDivisionFilter, domainDataStructure.AddRule);
            using var responseReader = await response.Content.CreateReaderAsync().ConfigureAwait(false);
            using var validatingReader = new RuleValidatingTextReader(responseReader, ruleParser, this._dataFileUrl);

            try
            {
                try
                {
                    await cacheProvider.SetAsync(validatingReader, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception exception) when (!validatingReader.HasFailed && (exception is IOException or UnauthorizedAccessException))
                {
                    //The download is intact, a failure of the cache must not make the rules unusable
                    RuleProviderLog.CacheWriteFailed(this._logger, exception);
                }

                //A cache provider does not have to read the data up to the end
                await validatingReader.ReadToCompletionAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (FormatException exception)
            {
                throw new RuleLoadException($"The data from {this._dataFileUrl} contains an invalid rule. {exception.Message}", exception);
            }

            base.SetDomainDataStructure(domainDataStructure);
        }
    }
}