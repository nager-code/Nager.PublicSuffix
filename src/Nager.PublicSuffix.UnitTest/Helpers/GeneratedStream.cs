using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Nager.PublicSuffix.UnitTest.Helpers
{
    /// <summary>
    /// A stream with data of any length, a prefix followed by repeated data. The data is generated while it is read and is never completely in memory.
    /// </summary>
    internal sealed class GeneratedStream : Stream
    {
        private readonly byte[] _prefix;
        private readonly byte[] _repeatedData;
        private readonly long _length;

        public GeneratedStream(
            byte[] prefix,
            byte[] repeatedData,
            long length)
        {
            this._prefix = prefix;
            this._repeatedData = repeatedData;
            this._length = length;
        }

        /// <summary>
        /// The number of bytes that were read
        /// </summary>
        public long BytesRead { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(Span<byte> buffer)
        {
            var count = (int)Math.Min(buffer.Length, this._length - this.BytesRead);

            for (var i = 0; i < count; i++)
            {
                var position = this.BytesRead + i;
                buffer[i] = position < this._prefix.Length
                    ? this._prefix[position]
                    : this._repeatedData[(position - this._prefix.Length) % this._repeatedData.Length];
            }

            this.BytesRead += count;

            return count;
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return this.Read(buffer.AsSpan(offset, count));
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            return new ValueTask<int>(this.Read(buffer.Span));
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            return Task.FromResult(this.Read(buffer.AsSpan(offset, count)));
        }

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
    }
}
