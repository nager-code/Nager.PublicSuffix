using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Nager.PublicSuffix.RuleProviders
{
    /// <summary>
    /// Passes the data of a response stream through and fails as soon as more than the maximum size is read
    /// </summary>
    /// <remarks>
    /// The length of the content is not always known in advance and a server can send more data than announced,
    /// the bytes that are actually read are counted.
    /// </remarks>
    internal sealed class SizeLimitedStream : Stream
    {
        private readonly Stream _stream;
        private readonly long _maximumSize;
        private long _bytesRead;

        /// <param name="stream">The stream with the data, it is disposed with this stream</param>
        /// <param name="maximumSize">The maximum number of bytes that can be read</param>
        public SizeLimitedStream(
            Stream stream,
            long maximumSize)
        {
            this._stream = stream;
            this._maximumSize = maximumSize;
        }

        /// <summary>
        /// Creates the exception for data that is larger than the maximum size
        /// </summary>
        /// <param name="maximumSize">The maximum number of bytes</param>
        public static InvalidDataException CreateException(long maximumSize)
        {
            return new InvalidDataException($"The data is larger than the maximum download size of {maximumSize} bytes");
        }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return this.Count(this._stream.Read(buffer, offset, count));
        }

        public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            return this.Count(await this._stream.ReadAsync(buffer, offset, count, cancellationToken).ConfigureAwait(false));
        }

#if NETSTANDARD2_1_OR_GREATER || NET6_0_OR_GREATER
        public override int Read(Span<byte> buffer)
        {
            return this.Count(this._stream.Read(buffer));
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            return this.Count(await this._stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false));
        }
#endif

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                this._stream.Dispose();
            }

            base.Dispose(disposing);
        }

        private int Count(int bytesRead)
        {
            this._bytesRead += bytesRead;
            if (this._bytesRead > this._maximumSize)
            {
                throw CreateException(this._maximumSize);
            }

            return bytesRead;
        }
    }
}
