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
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Nager.PublicSuffix.RuleProviders
{
    /// <summary>
    /// CachedHttp RuleProvider
    /// </summary>
    public class CachedHttpRuleProvider : BaseRuleProvider
    {
        private readonly string _dataFileUrl;
        private readonly ILogger<CachedHttpRuleProvider> _logger;
        private readonly ICacheProvider _cacheProvider;
        private readonly HttpClient _httpClient;
        private readonly TldRuleDivisionFilter _tldRuleDivisionFilter;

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
        /// If the cache has expired and the cache provider stores the validators of the download (<see cref="IRevalidatingCacheProvider"/>,
        /// for example the <see cref="LocalFileSystemCacheProvider"/>), the server is asked whether the list has changed (<c>If-None-Match</c>, <c>If-Modified-Since</c>).
        /// An unchanged list is not downloaded again, the expiration of the cache starts again and the data of the cache is used.
        /// With <paramref name="ignoreCache"/> the list is always downloaded.
        /// </para>
        /// </remarks>
        public override async Task BuildAsync(
            bool ignoreCache = false,
            CancellationToken cancellationToken = default)
        {
            var cacheIsUnusable = false;

            if (ignoreCache == false && this._cacheProvider.IsCacheValid())
            {
                this._logger.LogInformation($"{nameof(BuildAsync)} - Use data from cache");

                if (await this.TryBuildFromCacheAsync(cancellationToken).ConfigureAwait(false))
                {
                    return;
                }

                cacheIsUnusable = true;
                this._logger.LogWarning($"{nameof(BuildAsync)} - The data of the cache cannot be used");
            }

            this._logger.LogInformation($"{nameof(BuildAsync)} - Start downloading data from url");

            try
            {
                //After the cache has expired the server is asked whether the list has changed, an unchanged list is not downloaded again
                var cacheIsRevalidated = ignoreCache == false && cacheIsUnusable == false && await this.TryRevalidateCacheAsync(cancellationToken).ConfigureAwait(false);
                if (!cacheIsRevalidated)
                {
                    await this.BuildFromUrlAsync(cacheValidators: null, cancellationToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                //A cancellation by the caller is not a failure of the download
                throw;
            }
            catch (Exception exception)
            {
                var useExpiredCache = ignoreCache == false && cacheIsUnusable == false && base.GetDomainDataStructure() == null;
                if (useExpiredCache && await this.TryBuildFromExpiredCacheAsync(cancellationToken).ConfigureAwait(false))
                {
                    this._logger.LogWarning(exception, $"{nameof(BuildAsync)} - Failure on download, the expired data of the cache is used");

                    return;
                }

                this._logger.LogError(exception, $"{nameof(BuildAsync)} - Failure on download");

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
                this._logger.LogWarning(exception, $"{nameof(BuildAsync)} - Failure on reading the expired cache");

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
                    using var cacheReader = await streamingCacheProvider.GetReaderAsync().ConfigureAwait(false);
                    if (cacheReader == null)
                    {
                        return false;
                    }

                    return await base.CreateDomainDataStructureAsync(cacheReader, this._tldRuleDivisionFilter, cancellationToken).ConfigureAwait(false);
                }

                var ruleData = await this._cacheProvider.GetAsync().ConfigureAwait(false);
                if (string.IsNullOrEmpty(ruleData))
                {
                    return false;
                }

                using var reader = new StringReader(ruleData!);

                return await base.CreateDomainDataStructureAsync(reader, this._tldRuleDivisionFilter, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is RuleLoadException || exception is IOException || exception is UnauthorizedAccessException)
            {
                this._logger.LogWarning(exception, $"{nameof(BuildAsync)} - Failure on reading the cache");

                return false;
            }
        }

        /// <summary>
        /// Ask the server with the validators of the expired cache whether the list has changed (conditional request)
        /// </summary>
        /// <remarks>
        /// If the list has changed, the server sends the new list and the rules are built with it.
        /// If the list is unchanged (<c>304 Not Modified</c>), the expiration of the cache starts again and the rules are built with the data of the cache.
        /// </remarks>
        /// <returns><c>false</c> if the cache has no validators or its data cannot be used, the list must be downloaded in this case</returns>
        private async Task<bool> TryRevalidateCacheAsync(CancellationToken cancellationToken)
        {
            if (this._cacheProvider is not IRevalidatingCacheProvider revalidatingCacheProvider)
            {
                return false;
            }

            CacheValidators? cacheValidators;
            try
            {
                cacheValidators = await revalidatingCacheProvider.GetValidatorsAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                this._logger.LogWarning(exception, $"{nameof(BuildAsync)} - Failure on reading the validators of the cache");
                return false;
            }

            if (cacheValidators == null)
            {
                return false;
            }

            if (await this.BuildFromUrlAsync(cacheValidators, cancellationToken).ConfigureAwait(false))
            {
                //The list has changed, the new list is loaded
                return true;
            }

            if (await this.TryRenewCacheAsync(revalidatingCacheProvider, cacheValidators, cancellationToken).ConfigureAwait(false) &&
                await this.TryBuildFromCacheAsync(cancellationToken).ConfigureAwait(false))
            {
                this._logger.LogInformation($"{nameof(BuildAsync)} - The list has not changed, use data from cache");
                return true;
            }

            this._logger.LogWarning($"{nameof(BuildAsync)} - The list has not changed but the data of the cache cannot be used, the list is downloaded");
            return false;
        }

        /// <summary>
        /// The expiration of the cache starts again, the server has confirmed that the data is unchanged
        /// </summary>
        /// <returns><c>false</c> if the cache contains other data now or cannot be renewed</returns>
        private async Task<bool> TryRenewCacheAsync(
            IRevalidatingCacheProvider revalidatingCacheProvider,
            CacheValidators cacheValidators,
            CancellationToken cancellationToken)
        {
            try
            {
                return await revalidatingCacheProvider.RenewAsync(cacheValidators, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                this._logger.LogWarning(exception, $"{nameof(BuildAsync)} - Failure on renewing the cache");
                return false;
            }
        }

        /// <summary>
        /// Build the rules with the data of the url and store the data in the cache
        /// </summary>
        /// <param name="cacheValidators">The validators of the cache for a conditional request, null for a download of the list</param>
        /// <param name="cancellationToken"></param>
        /// <returns><c>false</c> if the server reports that the list of <paramref name="cacheValidators"/> is unchanged (<c>304 Not Modified</c>), nothing is loaded in this case</returns>
        private async Task<bool> BuildFromUrlAsync(
            CacheValidators? cacheValidators,
            CancellationToken cancellationToken)
        {
            //The timeout of the HttpClient ends with the headers of the response, the timeout is applied to the complete download
            using var downloadTimeout = new DownloadTimeout(this._httpClient, cancellationToken);

            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, this._dataFileUrl);
                cacheValidators?.AddTo(request);

                using var response = await this._httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, downloadTimeout.Token).ConfigureAwait(false);

                //Only a request with validators can be answered with 304, without validators the status code is an error
                if (cacheValidators != null && response.StatusCode == HttpStatusCode.NotModified)
                {
                    return false;
                }

                if (!response.IsSuccessStatusCode)
                {
                    throw new RuleLoadException($"Cannot load file from {this._dataFileUrl} StatusCode:{(int)response.StatusCode}");
                }

                using var pendingReadRegistration = downloadTimeout.EndPendingReadsOnCancellation(response);

                if (this._cacheProvider is IStreamingCacheProvider streamingCacheProvider)
                {
                    await this.BuildFromResponseAsync(response, streamingCacheProvider, downloadTimeout.Token).ConfigureAwait(false);
                    return true;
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
                    await this._cacheProvider.SetAsync(ruleData).ConfigureAwait(false);
                }
                catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
                {
                    //The rules are loaded, a failure of the cache must not make them unusable
                    this._logger.LogWarning(exception, $"{nameof(BuildAsync)} - The data cannot be stored in the cache");
                }

                return true;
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

            //With the validators of the response the next request after the expiration of the cache can be a conditional request
            var responseValidators = CacheValidators.FromResponse(response);

            try
            {
                try
                {
                    if (responseValidators != null && cacheProvider is IRevalidatingCacheProvider revalidatingCacheProvider)
                    {
                        await revalidatingCacheProvider.SetAsync(validatingReader, responseValidators, cancellationToken).ConfigureAwait(false);
                    }
                    else
                    {
                        await cacheProvider.SetAsync(validatingReader, cancellationToken).ConfigureAwait(false);
                    }
                }
                catch (Exception exception) when (!validatingReader.HasFailed && (exception is IOException || exception is UnauthorizedAccessException))
                {
                    //The download is intact, a failure of the cache must not make the rules unusable
                    this._logger.LogWarning(exception, $"{nameof(BuildAsync)} - The data cannot be stored in the cache");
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