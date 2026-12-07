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
    public class SimpleHttpRuleProvider : BaseRuleProvider, IDisposable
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

            this._disposeHttpClient = httpClient == null;
            this._httpClient = httpClient ?? new HttpClient();
            this._tldRuleDivisionFilter = tldRuleDivisionFilter;

            this._dataFileUrl = base.GetDataUrl(configuration);
            this._tldRuleDivisionFilter = base.GetTldRuleDivisionFilter(configuration, tldRuleDivisionFilter);
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            this.Dispose(true);
            GC.SuppressFinalize(this);
        }

        /// <inheritdoc/>
        protected virtual void Dispose(bool disposing)
        {
            if (this._disposed)
            {
                return;
            }

            if (disposing)
            {
                if (this._disposeHttpClient)
                {
                    this._httpClient.Dispose();
                }
            }

            this._disposed = true;
        }

        /// <inheritdoc/>
        public override async Task<bool> BuildAsync(
            bool ignoreCache = false,
            CancellationToken cancellationToken = default)
        {
            this._logger.LogInformation($"{nameof(BuildAsync)} - Start downloading data from url");

            try
            {
                //Parse the rules while the response is received, the response is not buffered
                using var response = await this._httpClient.GetAsync(this._dataFileUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    throw new RuleLoadException($"Cannot load file from {this._dataFileUrl} StatusCode:{(int)response.StatusCode}");
                }

                using var reader = await response.Content.CreateReaderAsync().ConfigureAwait(false);

                return await base.CreateDomainDataStructureAsync(reader, this._tldRuleDivisionFilter, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not FormatException)
            {
                this._logger.LogError(exception, $"{nameof(BuildAsync)} - Failure on download");

                return false;
            }
        }

        /// <summary>
        /// Load the public suffix data from the given url
        /// </summary>
        /// <param name="url"></param>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        public async Task<string> LoadFromUrlAsync(
            string url,
            CancellationToken cancellationToken)
        {
            using var response = await this._httpClient.GetAsync(url, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new RuleLoadException($"Cannot load file from {url} StatusCode:{(int)response.StatusCode}");
            }

            return await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        }
    }
}