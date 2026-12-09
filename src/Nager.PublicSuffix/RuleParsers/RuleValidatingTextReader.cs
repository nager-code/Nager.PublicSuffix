using Nager.PublicSuffix.Exceptions;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Nager.PublicSuffix.RuleParsers
{
    /// <summary>
    /// Passes the data of another reader through and parses the rules of it at the same time.<para />
    /// A consumer that stores the data (a cache) receives an exception instead of the end of the data
    /// if the data is not a valid public suffix list, so invalid data is never stored completely.
    /// </summary>
    internal sealed class RuleValidatingTextReader : TextReader
    {
        private const int NothingPeeked = -2;

        private readonly TextReader _reader;
        private readonly TldRuleStreamParser _ruleParser;
        private readonly string _source;
        private readonly char[] _singleCharacter = new char[1];

        private int _peekedCharacter = NothingPeeked;

        /// <param name="reader">The reader with the data</param>
        /// <param name="ruleParser">The parser that receives the data</param>
        /// <param name="source">The origin of the data for the message of an exception</param>
        public RuleValidatingTextReader(
            TextReader reader,
            TldRuleStreamParser ruleParser,
            string source)
        {
            this._reader = reader;
            this._ruleParser = ruleParser;
            this._source = source;
        }

        /// <summary>
        /// The end of the data is reached and the data is a valid public suffix list
        /// </summary>
        public bool IsCompleted { get; private set; }

        /// <summary>
        /// Reading or parsing the data has failed, the failure is not caused by the consumer of this reader
        /// </summary>
        public bool HasFailed { get; private set; }

        /// <summary>
        /// Read (and parse) the remaining data, for a consumer that has not read up to the end
        /// </summary>
        public async Task ReadToCompletionAsync(CancellationToken cancellationToken)
        {
            var buffer = new char[4096];

            while (!this.IsCompleted)
            {
#if NETSTANDARD2_1_OR_GREATER || NET6_0_OR_GREATER
                await this.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false);
#else
                cancellationToken.ThrowIfCancellationRequested();
                await this.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false);
#endif
            }
        }

        public override int Peek()
        {
            if (this._peekedCharacter == NothingPeeked)
            {
                this._peekedCharacter = this.Guard(() => this._reader.Read());
            }

            if (this._peekedCharacter < 0)
            {
                //A consumer can detect the end of the data with Peek, it must receive the exception for invalid data too
                this.Complete();
            }

            return this._peekedCharacter;
        }

        public override int Read()
        {
            var character = this._peekedCharacter;
            if (character == NothingPeeked)
            {
                character = this.Guard(() => this._reader.Read());
            }
            else if (character >= 0)
            {
                this._peekedCharacter = NothingPeeked;
            }

            if (character < 0)
            {
                this.Complete();
                return -1;
            }

            this._singleCharacter[0] = (char)character;
            this.Parse(this._singleCharacter.AsSpan());

            return character;
        }

        public override int Read(char[] buffer, int index, int count)
        {
            if (count == 0)
            {
                return 0;
            }

            if (this.TryReadPeekedCharacter(buffer, index, out var peekedCount))
            {
                return peekedCount;
            }

            var charsRead = this.Guard(() => this._reader.Read(buffer, index, count));

            return this.Process(buffer.AsSpan(index, charsRead));
        }

        public override async Task<int> ReadAsync(char[] buffer, int index, int count)
        {
            if (count == 0)
            {
                return 0;
            }

            if (this.TryReadPeekedCharacter(buffer, index, out var peekedCount))
            {
                return peekedCount;
            }

            int charsRead;
            try
            {
                charsRead = await this._reader.ReadAsync(buffer, index, count).ConfigureAwait(false);
            }
            catch
            {
                this.HasFailed = true;
                throw;
            }

            return this.Process(buffer.AsSpan(index, charsRead));
        }

#if NETSTANDARD2_1_OR_GREATER || NET6_0_OR_GREATER
        public override async ValueTask<int> ReadAsync(Memory<char> buffer, CancellationToken cancellationToken = default)
        {
            if (buffer.IsEmpty)
            {
                return 0;
            }

            if (this._peekedCharacter != NothingPeeked)
            {
                var character = this.Read();
                if (character < 0)
                {
                    return 0;
                }

                buffer.Span[0] = (char)character;
                return 1;
            }

            int charsRead;
            try
            {
                charsRead = await this._reader.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                this.HasFailed = true;
                throw;
            }

            return this.Process(buffer.Span.Slice(0, charsRead));
        }
#endif

        private bool TryReadPeekedCharacter(char[] buffer, int index, out int charsRead)
        {
            charsRead = 0;

            if (this._peekedCharacter == NothingPeeked)
            {
                return false;
            }

            var character = this.Read();
            if (character >= 0)
            {
                buffer[index] = (char)character;
                charsRead = 1;
            }

            return true;
        }

        private int Process(ReadOnlySpan<char> data)
        {
            if (data.IsEmpty)
            {
                this.Complete();
                return 0;
            }

            this.Parse(data);

            return data.Length;
        }

        private void Parse(ReadOnlySpan<char> data)
        {
            try
            {
                this._ruleParser.Append(data);
            }
            catch
            {
                this.HasFailed = true;
                throw;
            }
        }

        private void Complete()
        {
            if (this.IsCompleted)
            {
                return;
            }

            try
            {
                this._ruleParser.Complete();

                if (this._ruleParser.RuleCount == 0)
                {
                    throw new RuleLoadException($"The data from {this._source} does not contain a rule");
                }
            }
            catch
            {
                this.HasFailed = true;
                throw;
            }

            this.IsCompleted = true;
        }

        private int Guard(Func<int> read)
        {
            try
            {
                return read();
            }
            catch
            {
                this.HasFailed = true;
                throw;
            }
        }
    }
}
