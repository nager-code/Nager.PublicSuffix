using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Nager.PublicSuffix.UnitTest.Helpers
{
    /// <summary>
    /// A response stream of a server that sends the first part of the data and then nothing more, the connection stays open.<para />
    /// A pending read does not observe the cancellation token, like a read via a <see cref="TextReader"/>. It only ends with the disposal of the stream.
    /// </summary>
    internal sealed class StalledStream : Stream
    {
        private readonly byte[] _data;
        private readonly TaskCompletionSource<int> _pendingRead = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _position;

        public StalledStream(byte[] data)
        {
            this._data = data;
        }

        /// <summary>
        /// The stream was disposed, the connection to the server is closed
        /// </summary>
        public bool IsDisposed => this._pendingRead.Task.IsCompleted;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (this._position < this._data.Length)
            {
                var length = Math.Min(buffer.Length, this._data.Length - this._position);
                this._data.AsSpan(this._position, length).CopyTo(buffer.Span);
                this._position += length;

                return new ValueTask<int>(length);
            }

            return new ValueTask<int>(this._pendingRead.Task);
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            return this.ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return this.ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();
        }

        protected override void Dispose(bool disposing)
        {
            this._pendingRead.TrySetException(new IOException("The connection was closed"));

            base.Dispose(disposing);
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
