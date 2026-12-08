using Nager.PublicSuffix.Exceptions;
using System;
using System.Net.Http;
using System.Threading;

namespace Nager.PublicSuffix.RuleProviders
{
    /// <summary>
    /// Limits the duration of a complete download to the timeout of the <see cref="HttpClient"/>
    /// </summary>
    /// <remarks>
    /// The rules are parsed while the response is received (<see cref="HttpCompletionOption.ResponseHeadersRead"/>).
    /// The timeout of the HttpClient ends in this case with the headers of the response,
    /// a server that stops sending the content would block the download forever.
    /// </remarks>
    internal sealed class DownloadTimeout : IDisposable
    {
        private readonly CancellationTokenSource _cancellationTokenSource;
        private readonly CancellationToken _callerCancellationToken;
        private readonly TimeSpan _timeout;

        /// <summary>
        /// Starts the timeout
        /// </summary>
        /// <param name="httpClient">The HttpClient of the download, its timeout is used for the complete download</param>
        /// <param name="cancellationToken">The token of the caller</param>
        public DownloadTimeout(
            HttpClient httpClient,
            CancellationToken cancellationToken)
        {
            this._callerCancellationToken = cancellationToken;
            this._timeout = httpClient.Timeout;

            this._cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            if (this._timeout != Timeout.InfiniteTimeSpan)
            {
                this._cancellationTokenSource.CancelAfter(this._timeout);
            }
        }

        /// <summary>
        /// The token for the download, it is canceled by the caller or if the timeout has elapsed
        /// </summary>
        public CancellationToken Token => this._cancellationTokenSource.Token;

        /// <summary>
        /// Indicates whether the timeout has elapsed, a cancellation by the caller is not a timeout
        /// </summary>
        public bool HasElapsed => this._cancellationTokenSource.IsCancellationRequested && !this._callerCancellationToken.IsCancellationRequested;

        /// <summary>
        /// Ends a pending read of the content if the download is canceled
        /// </summary>
        /// <remarks>
        /// Not every read of a <see cref="System.IO.TextReader"/> accepts a token, the disposal of the response ends every pending read.
        /// </remarks>
        /// <param name="response">The response of the download</param>
        /// <returns>The registration, it must be disposed before the response</returns>
        public CancellationTokenRegistration EndPendingReadsOnCancellation(HttpResponseMessage response)
        {
            return this.Token.Register(state => ((IDisposable)state!).Dispose(), response);
        }

        /// <summary>
        /// Creates the exception for a download that was not completed within the timeout
        /// </summary>
        /// <param name="dataFileUrl">The url of the download</param>
        /// <param name="exception">The exception that ended the download</param>
        public RuleLoadException CreateException(
            string dataFileUrl,
            Exception exception)
        {
            var timeoutException = new TimeoutException($"The download was not completed within the timeout of the HttpClient ({this._timeout})", exception);

            return new RuleLoadException($"Cannot load file from {dataFileUrl}. {timeoutException.Message}", timeoutException);
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            this._cancellationTokenSource.Dispose();
        }
    }
}
