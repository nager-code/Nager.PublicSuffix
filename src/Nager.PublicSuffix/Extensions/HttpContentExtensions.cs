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
        /// Create a reader for the content of a http response, the content is not buffered.
        /// </summary>
        /// <param name="httpContent"></param>
        /// <returns>The reader, it uses the charset of the content and UTF-8 if no known charset is specified</returns>
        internal static async Task<TextReader> CreateReaderAsync(this HttpContent httpContent)
        {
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

            var stream = await httpContent.ReadAsStreamAsync().ConfigureAwait(false);
            return new StreamReader(stream, encoding, detectEncodingFromByteOrderMarks: true, bufferSize: 4096);
        }
    }
}
