using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Nager.PublicSuffix.Exceptions;
using Nager.PublicSuffix.Extensions;
using Nager.PublicSuffix.Models;
using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Nager.PublicSuffix.RuleProviders
{
    /// <summary>
    /// Simple Http RuleProvider
    /// </summary>
    public sealed class SimpleHttpRuleProvider : BaseRuleProvider, IDisposable
    {
        private bool _disposed;
        private readonly string _dataFileUrl;
        private readonly ILogger<SimpleHttpRuleProvider> _logger;
        private readonly HttpClient _httpClient;
        private readonly bool _disposeHttpClient;
        private readonly TldRuleDivisionFilter _tldRuleDivisionFilter;

        /// <summary>
        /// Simple Http RuleProvider<br/>
        /// Loads the public suffix definition file from the official website
        /// </summary>
        /// <remarks>It is possible to overwrite the url via configuration parameters <c>Nager:PublicSuffix:DataUrl</c></remarks>
        /// <param name="configuration"></param>
        /// <param name="httpClient"></param>
        /// <param name="logger"></param>
        /// <param name="tldRuleDivisionFilter"></param>
        public SimpleHttpRuleProvider(
            IConfiguration? configuration = null,
            HttpClient? httpClient = null,
            ILogger<SimpleHttpRuleProvider>? logger = null,
            TldRuleDivisionFilter tldRuleDivisionFilter = TldRuleDivisionFilter.All)
        {
            this._logger = logger ?? new NullLogger<SimpleHttpRuleProvider>();

            this._disposeHttpClient = httpClient is null;
            this._httpClient = httpClient ?? new HttpClient();

            this._dataFileUrl = base.GetDataUrl(configuration);
            this._tldRuleDivisionFilter = base.GetTldRuleDivisionFilter(configuration, tldRuleDivisionFilter);
        }

        /// <inheritdoc/>
        /// <remarks>Disposes the <see cref="HttpClient"/> only if the rule provider has created it</remarks>
        public void Dispose()
        {
            if (this._disposed)
            {
                return;
            }

            if (this._disposeHttpClient)
            {
                this._httpClient.Dispose();
            }

            this._disposed = true;
        }

        /// <inheritdoc/>
        /// <remarks>
        /// Every call downloads the list. A call while another call downloads the list does not start a second download,
        /// it waits and uses the rules of the running download. If the running download fails, the call downloads the list itself.
        /// If the list cannot be loaded, the rules of a previous successful call are kept.
        /// </remarks>
        public override Task BuildAsync(
            bool ignoreCache = false,
            CancellationToken cancellationToken = default)
        {
            return base.RunBuildAsync(() => this.DownloadAsync(cancellationToken), useRulesOfRunningBuild: true, cancellationToken);
        }

        private async Task DownloadAsync(CancellationToken cancellationToken)
        {
            RuleProviderLog.DownloadStarted(this._logger, this._dataFileUrl);

            //The timeout of the HttpClient ends with the headers of the response, the timeout is applied to the complete download
            using var downloadTimeout = new DownloadTimeout(this._httpClient, cancellationToken);

            try
            {
                //Parse the rules while the response is received, the response is not buffered
                using var response = await this._httpClient.GetAsync(this._dataFileUrl, HttpCompletionOption.ResponseHeadersRead, downloadTimeout.Token).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    throw new RuleLoadException($"Cannot load file from {this._dataFileUrl} StatusCode:{(int)response.StatusCode}");
                }

                using var pendingReadRegistration = downloadTimeout.EndPendingReadsOnCancellation(response);
                using var reader = await response.Content.CreateReaderAsync().ConfigureAwait(false);

                if (!await base.CreateDomainDataStructureAsync(reader, this._tldRuleDivisionFilter, downloadTimeout.Token).ConfigureAwait(false))
                {
                    throw new RuleLoadException($"The data from {this._dataFileUrl} does not contain a rule");
                }
            }
            catch (Exception exception) when (downloadTimeout.HasElapsed)
            {
                var ruleLoadException = downloadTimeout.CreateException(this._dataFileUrl, exception);
                RuleProviderLog.DownloadFailed(this._logger, this._dataFileUrl, ruleLoadException);

                throw ruleLoadException;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                //A cancellation by the caller is not a failure of the download
                throw;
            }
            catch (Exception exception) when (cancellationToken.IsCancellationRequested)
            {
                //A pending read that is ended by the disposal of the response does not fail with an OperationCanceledException
                throw new OperationCanceledException("The download was canceled", exception, cancellationToken);
            }
            catch (RuleLoadException exception)
            {
                RuleProviderLog.DownloadFailed(this._logger, this._dataFileUrl, exception);

                throw;
            }
            catch (Exception exception)
            {
                RuleProviderLog.DownloadFailed(this._logger, this._dataFileUrl, exception);

                throw new RuleLoadException($"Cannot load file from {this._dataFileUrl}. {exception.Message}", exception);
            }
        }
    }
}