using Nager.PublicSuffix.Exceptions;
using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Nager.PublicSuffix.RuleProviders
{
    /// <summary>
    /// The download of the public suffix list, the <see cref="SimpleHttpRuleProvider"/> and the <see cref="CachedHttpRuleProvider"/> use it
    /// </summary>
    internal static class HttpRuleDownloader
    {
        /// <summary>
        /// Downloads the list and passes the response to <paramref name="processResponse"/>
        /// </summary>
        /// <remarks>
        /// The content of the response is not buffered, <paramref name="processResponse"/> reads it while it is received.
        /// The timeout of the <see cref="HttpClient"/> is applied to the complete download, a pending read of the content is ended by the disposal of the response.
        /// </remarks>
        /// <param name="httpClient">The HttpClient of the rule provider</param>
        /// <param name="dataFileUrl">The url of the list</param>
        /// <param name="processResponse">Reads the content of a successful response, it gets the token of the download (caller and timeout)</param>
        /// <param name="cancellationToken">The token of the caller</param>
        /// <exception cref="RuleLoadException">
        /// The response has no success status code, the download was not completed within the timeout (<see cref="TimeoutException"/> as inner exception)
        /// or it failed with another exception (inner exception). A <see cref="RuleLoadException"/> of <paramref name="processResponse"/> is passed on.
        /// </exception>
        /// <exception cref="OperationCanceledException">The download was canceled via <paramref name="cancellationToken"/>.</exception>
        internal static async Task DownloadAsync(
            HttpClient httpClient,
            string dataFileUrl,
            Func<HttpResponseMessage, CancellationToken, Task> processResponse,
            CancellationToken cancellationToken)
        {
            //The timeout of the HttpClient ends with the headers of the response, the timeout is applied to the complete download
            using var downloadTimeout = new DownloadTimeout(httpClient, cancellationToken);

            try
            {
                using var response = await httpClient.GetAsync(dataFileUrl, HttpCompletionOption.ResponseHeadersRead, downloadTimeout.Token).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    throw new RuleLoadException($"Cannot load file from {dataFileUrl} StatusCode:{(int)response.StatusCode}");
                }

                using var pendingReadRegistration = downloadTimeout.EndPendingReadsOnCancellation(response);

                await processResponse(response, downloadTimeout.Token).ConfigureAwait(false);
            }
            catch (Exception exception) when (downloadTimeout.HasElapsed)
            {
                throw downloadTimeout.CreateException(dataFileUrl, exception);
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
            catch (RuleLoadException)
            {
                throw;
            }
            catch (Exception exception)
            {
                throw new RuleLoadException($"Cannot load file from {dataFileUrl}. {exception.Message}", exception);
            }
        }
    }
}
