using Nager.PublicSuffix.Models;
using System;
using System.Buffers;

namespace Nager.PublicSuffix.RuleParsers
{
    /// <summary>
    /// Parses public suffix list data that is pushed in chunks of any size, only an incomplete line is buffered
    /// </summary>
    /// <remarks>
    /// An incomplete line is only buffered up to <see cref="TldRuleParser.MaximumLineLength"/> characters,
    /// data without line breaks does not use more memory.
    /// </remarks>
    internal sealed class TldRuleStreamParser : IDisposable
    {
        private readonly TldRuleParser _ruleParser;
        private readonly Action<TldRule> _ruleHandler;

        private char[] _buffer = ArrayPool<char>.Shared.Rent(256);
        private int _bufferedLength;
        private TldRuleDivision _activeDivision = TldRuleDivision.Unknown;
        private int _ruleCount;
        private bool _disposed;

        public TldRuleStreamParser(
            TldRuleDivisionFilter tldRuleDivisionFilter,
            Action<TldRule> ruleHandler)
        {
            this._ruleParser = new TldRuleParser(tldRuleDivisionFilter);
            this._ruleHandler = ruleHandler;
        }

        /// <summary>
        /// Number of rules passed to the rule handler
        /// </summary>
        public int RuleCount => this._ruleCount;

        /// <summary>
        /// Parse the next chunk of the data
        /// </summary>
        /// <exception cref="FormatException">The data contains an invalid rule or a line that is longer than the maximum</exception>
        public void Append(ReadOnlySpan<char> data)
        {
            if (this._bufferedLength > 0)
            {
                //Complete the line from the previous chunk
                var lineEnd = data.IndexOfAny('\n', '\r');
                if (lineEnd < 0)
                {
                    this.BufferIncompleteLine(data);
                    return;
                }

                //The line is checked before it is buffered, the line break is not part of the line
                if (this._bufferedLength + lineEnd > TldRuleParser.MaximumLineLength)
                {
                    throw TldRuleParser.CreateLineTooLongException();
                }

                this.Buffer(data.Slice(0, lineEnd + 1));
                this._ruleParser.ParseCompleteLines(this._buffer.AsSpan(0, this._bufferedLength), this._ruleHandler, ref this._activeDivision, ref this._ruleCount);
                this._bufferedLength = 0;

                data = data.Slice(lineEnd + 1);
            }

            var consumedLength = this._ruleParser.ParseCompleteLines(data, this._ruleHandler, ref this._activeDivision, ref this._ruleCount);
            this.BufferIncompleteLine(data.Slice(consumedLength));
        }

        /// <summary>
        /// Parse the last line, it does not have to end with a newline
        /// </summary>
        /// <exception cref="FormatException">The data contains an invalid rule</exception>
        public void Complete()
        {
            var lastTldRule = this._ruleParser.ParseLine(this._buffer.AsSpan(0, this._bufferedLength), ref this._activeDivision);
            this._bufferedLength = 0;

            if (lastTldRule is not null)
            {
                this._ruleHandler(lastTldRule);
                this._ruleCount++;
            }
        }

        public void Dispose()
        {
            if (this._disposed)
            {
                return;
            }

            this._disposed = true;
            ArrayPool<char>.Shared.Return(this._buffer);
        }

        /// <summary>
        /// Buffer the begin of a line without line break, the buffer only grows up to the maximum length of a line
        /// </summary>
        private void BufferIncompleteLine(ReadOnlySpan<char> data)
        {
            if (this._bufferedLength + data.Length > TldRuleParser.MaximumLineLength)
            {
                throw TldRuleParser.CreateLineTooLongException();
            }

            this.Buffer(data);
        }

        private void Buffer(ReadOnlySpan<char> data)
        {
            if (data.IsEmpty)
            {
                return;
            }

            var requiredLength = this._bufferedLength + data.Length;
            if (requiredLength > this._buffer.Length)
            {
                var largerBuffer = ArrayPool<char>.Shared.Rent(Math.Max(requiredLength, this._buffer.Length * 2));
                Array.Copy(this._buffer, largerBuffer, this._bufferedLength);
                ArrayPool<char>.Shared.Return(this._buffer);
                this._buffer = largerBuffer;
            }

            data.CopyTo(this._buffer.AsSpan(this._bufferedLength));
            this._bufferedLength = requiredLength;
        }
    }
}
