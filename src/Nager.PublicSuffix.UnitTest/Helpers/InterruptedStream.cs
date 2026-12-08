using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Nager.PublicSuffix.UnitTest.Helpers
{
    /// <summary>
    /// A response stream that loses the connection after <c>failAtPosition</c> bytes, like an aborted download.<para />
    /// After the failure the stream reports the end of the data, a consumer that ignores the failure receives a truncated list.
    /// </summary>
    internal sealed class InterruptedStream : Stream
    {
        private readonly byte[] _data;
        private readonly int _failAtPosition;
        private int _position;
        private bool _failed;

        public InterruptedStream(
            byte[] data,
            int failAtPosition)
        {
            this._data = data;
            this._failAtPosition = Math.Min(failAtPosition, data.Length);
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

        public override int Read(Span<byte> buffer)
        {
            if (this._failed)
            {
                return 0;
            }

            if (this._position >= this._failAtPosition)
            {
                this._failed = true;
                throw new IOException("Connection lost");
            }

            var length = Math.Min(buffer.Length, this._failAtPosition - this._position);
            this._data.AsSpan(this._position, length).CopyTo(buffer);
            this._position += length;

            return length;
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return this.Read(buffer.AsSpan(offset, count));
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            try
            {
                return new ValueTask<int>(this.Read(buffer.Span));
            }
            catch (IOException exception)
            {
                return ValueTask.FromException<int>(exception);
            }
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            return this.ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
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
