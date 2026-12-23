using Nager.PublicSuffix.RuleProviders;
using System;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace Nager.PublicSuffix.Extensions
{
    /// <summary>
    /// HttpContent Extensions
    /// </summary>
    internal static class HttpContentExtensions
    {
        /// <summary>
        /// The maximum size of a download (16 MiB), the Public Suffix List has about 350 KB
        /// </summary>
        /// <remarks>
        /// The url of the list can be configured, a mirror or proxy that sends a large response must not use all the memory or fill the cache.
        /// </remarks>
        internal const long MaximumDownloadSize = 16 * 1024 * 1024;

        /// <summary>
        /// Create a reader for the content of a http response, the content is not buffered.
        /// </summary>
        /// <param name="httpContent"></param>
        /// <returns>
        /// The reader, it uses the charset of the content and UTF-8 if no known charset is specified.
        /// A read throws an <see cref="InvalidDataException"/> as soon as the content is larger than <see cref="MaximumDownloadSize"/>.
        /// </returns>
        /// <exception cref="InvalidDataException">The announced length of the content is larger than <see cref="MaximumDownloadSize"/></exception>
        internal static async Task<TextReader> CreateReaderAsync(this HttpContent httpContent)
        {
            //A response that is announced too large fails before its content is read
            if (httpContent.Headers.ContentLength > MaximumDownloadSize)
            {
                throw SizeLimitedStream.CreateException(MaximumDownloadSize);
            }

            var encoding = Encoding.UTF8;

            var charSet = httpContent.Headers.ContentType?.CharSet;
            if (!string.IsNullOrEmpty(charSet))
            {
                try
                {
                    encoding = Encoding.GetEncoding(charSet!.Trim('"'));
                }
                catch (ArgumentException)
                {
                    //Unknown charset, use the default
                }
            }

            //The length of the content is not always announced and a server can send more data, the bytes that are read are counted
            var stream = new SizeLimitedStream(await httpContent.ReadAsStreamAsync().ConfigureAwait(false), MaximumDownloadSize);
            return new StreamReader(stream, encoding, detectEncodingFromByteOrderMarks: true, bufferSize: 4096);
        }
    }
}
