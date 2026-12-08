using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Nager.PublicSuffix.UnitTest.Helpers
{
    /// <summary>
    /// A reader that returns at most <c>chunkSize</c> characters per read, like a slow network stream
    /// </summary>
    public class ChunkedStringReader : TextReader
    {
        private readonly string _data;
        private readonly int _chunkSize;
        private readonly int _failAtPosition;
        private int _position;

        public ChunkedStringReader(
            string data,
            int chunkSize,
            int failAtPosition = -1)
        {
            this._data = data;
            this._chunkSize = chunkSize;
            this._failAtPosition = failAtPosition;
        }

        public override int Read(char[] buffer, int index, int count)
        {
            return this.Read(buffer.AsSpan(index, count));
        }

        public override int Read(Span<char> buffer)
        {
            if (this._failAtPosition >= 0 && this._position >= this._failAtPosition)
            {
                throw new IOException("Connection lost");
            }

            var length = Math.Min(Math.Min(this._chunkSize, buffer.Length), this._data.Length - this._position);
            this._data.AsSpan(this._position, length).CopyTo(buffer);
            this._position += length;

            return length;
        }

        public override Task<int> ReadAsync(char[] buffer, int index, int count)
        {
            return Task.FromResult(this.Read(buffer, index, count));
        }

        public override ValueTask<int> ReadAsync(Memory<char> buffer, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            return new ValueTask<int>(this.Read(buffer.Span));
        }
    }
}
