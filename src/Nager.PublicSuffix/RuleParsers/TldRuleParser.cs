using Nager.PublicSuffix.Models;
using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Nager.PublicSuffix.RuleParsers
{
    /// <summary>
    /// TldRuleParser
    /// </summary>
    public sealed class TldRuleParser
    {
        private const int BufferSize = 4096;

        /// <summary>
        /// The maximum length of a line, a comment included. The longest line of the Public Suffix List has about 150 characters.
        /// </summary>
        /// <remarks>
        /// Without a limit a line without line break is buffered completely,
        /// data that is not a public suffix list (a large file or a response without line breaks) could use all the memory.
        /// </remarks>
        internal const int MaximumLineLength = 16 * 1024;

        private readonly TldRuleDivisionFilter _tldRuleDivisionFilter;

        /// <summary>
        /// TldRuleParser
        /// </summary>
        /// <param name="tldRuleDivisionFilter"></param>
        public TldRuleParser(TldRuleDivisionFilter tldRuleDivisionFilter)
        {
            this._tldRuleDivisionFilter = tldRuleDivisionFilter;
        }

        /// <summary>
        /// ParseRules
        /// </summary>
        /// <remarks>The rules are parsed lazily while the result is enumerated</remarks>
        /// <param name="data"></param>
        /// <returns></returns>
        /// <exception cref="FormatException">The data contains an invalid rule or a line with more than 16384 characters, thrown during the enumeration</exception>
        public IEnumerable<TldRule> ParseRules(string data)
        {
            var activeDivision = TldRuleDivision.Unknown;
            var lineStart = 0;

            while (lineStart < data.Length)
            {
                var lineLength = data.AsSpan(lineStart).IndexOfAny('\n', '\r');
                if (lineLength < 0)
                {
                    lineLength = data.Length - lineStart;
                }

                var tldRule = this.ParseLine(data.AsSpan(lineStart, lineLength), ref activeDivision);
                if (tldRule is not null)
                {
                    yield return tldRule;
                }

                lineStart += lineLength + 1;
            }
        }

        /// <summary>
        /// ParseRules
        /// </summary>
        /// <remarks>The rules are parsed lazily while the result is enumerated</remarks>
        /// <param name="lines"></param>
        /// <returns></returns>
        /// <exception cref="FormatException">A line is an invalid rule or has more than 16384 characters, thrown during the enumeration</exception>
        public IEnumerable<TldRule> ParseRules(IEnumerable<string> lines)
        {
            var activeDivision = TldRuleDivision.Unknown;

            foreach (var line in lines)
            {
                var tldRule = this.ParseLine(line.AsSpan(), ref activeDivision);
                if (tldRule is not null)
                {
                    yield return tldRule;
                }
            }
        }

        /// <summary>
        /// Parse the rules of a reader in small chunks, without loading the whole data into memory
        /// </summary>
        /// <remarks>Only an incomplete line is buffered, a line with more than 16384 characters is not valid.</remarks>
        /// <param name="reader">The reader providing the public suffix list data</param>
        /// <param name="ruleHandler">Is called for every parsed rule</param>
        /// <param name="cancellationToken"></param>
        /// <returns>The number of parsed rules</returns>
        /// <exception cref="FormatException">The data contains an invalid rule or a line with more than 16384 characters</exception>
        public async Task<int> ParseRulesAsync(
            TextReader reader,
            Action<TldRule> ruleHandler,
            CancellationToken cancellationToken = default)
        {
            var activeDivision = TldRuleDivision.Unknown;
            var ruleCount = 0;

            var buffer = ArrayPool<char>.Shared.Rent(BufferSize);
            var bufferedLength = 0;

            try
            {
                while (true)
                {
                    if (bufferedLength == buffer.Length)
                    {
                        //The current line does not fit into the buffer
                        var largerBuffer = ArrayPool<char>.Shared.Rent(buffer.Length * 2);
                        Array.Copy(buffer, largerBuffer, bufferedLength);
                        ArrayPool<char>.Shared.Return(buffer);
                        buffer = largerBuffer;
                    }

#if NETSTANDARD2_1_OR_GREATER || NET6_0_OR_GREATER
                    var charsRead = await reader.ReadAsync(buffer.AsMemory(bufferedLength), cancellationToken).ConfigureAwait(false);
#else
                    cancellationToken.ThrowIfCancellationRequested();
                    var charsRead = await reader.ReadAsync(buffer, bufferedLength, buffer.Length - bufferedLength).ConfigureAwait(false);
#endif
                    if (charsRead == 0)
                    {
                        break;
                    }

                    bufferedLength += charsRead;

                    //Parse all complete lines and keep the begin of an incomplete line for the next read
                    var consumedLength = this.ParseCompleteLines(buffer.AsSpan(0, bufferedLength), ruleHandler, ref activeDivision, ref ruleCount);
                    bufferedLength -= consumedLength;

                    //The buffer only grows for a line that is not longer than the maximum
                    if (bufferedLength > MaximumLineLength)
                    {
                        throw CreateLineTooLongException();
                    }

                    if (consumedLength > 0 && bufferedLength > 0)
                    {
                        Array.Copy(buffer, consumedLength, buffer, 0, bufferedLength);
                    }
                }

                //The last line does not have to end with a newline
                var lastTldRule = this.ParseLine(buffer.AsSpan(0, bufferedLength), ref activeDivision);
                if (lastTldRule is not null)
                {
                    ruleHandler(lastTldRule);
                    ruleCount++;
                }
            }
            finally
            {
                ArrayPool<char>.Shared.Return(buffer);
            }

            return ruleCount;
        }

        internal int ParseCompleteLines(
            ReadOnlySpan<char> data,
            Action<TldRule> ruleHandler,
            ref TldRuleDivision activeDivision,
            ref int ruleCount)
        {
            var consumedLength = 0;

            while (true)
            {
                var lineLength = data.Slice(consumedLength).IndexOfAny('\n', '\r');
                if (lineLength < 0)
                {
                    return consumedLength;
                }

                var tldRule = this.ParseLine(data.Slice(consumedLength, lineLength), ref activeDivision);
                if (tldRule is not null)
                {
                    ruleHandler(tldRule);
                    ruleCount++;
                }

                consumedLength += lineLength + 1;
            }
        }

        internal TldRule? ParseLine(
            ReadOnlySpan<char> line,
            ref TldRuleDivision activeDivision)
        {
            //The same limit applies to data that is already in memory, the result does not depend on the source of the data
            if (line.Length > MaximumLineLength)
            {
                throw CreateLineTooLongException();
            }

            line = line.Trim();

            //Ignore empty lines
            if (line.IsEmpty)
            {
                return null;
            }

            //Ignore comments (and set Division)
            if (line.StartsWith("//", StringComparison.Ordinal))
            {
                //Detect Division
                if (line.StartsWith("// ===BEGIN ICANN DOMAINS===", StringComparison.OrdinalIgnoreCase))
                {
                    activeDivision = TldRuleDivision.ICANN;
                }
                else if (line.StartsWith("// ===END ICANN DOMAINS===", StringComparison.OrdinalIgnoreCase))
                {
                    activeDivision = TldRuleDivision.Unknown;
                }
                else if (line.StartsWith("// ===BEGIN PRIVATE DOMAINS===", StringComparison.OrdinalIgnoreCase))
                {
                    activeDivision = TldRuleDivision.Private;
                }
                else if (line.StartsWith("// ===END PRIVATE DOMAINS===", StringComparison.OrdinalIgnoreCase))
                {
                    activeDivision = TldRuleDivision.Unknown;
                }

                return null;
            }

            if (activeDivision == TldRuleDivision.Private &&
                this._tldRuleDivisionFilter == TldRuleDivisionFilter.ICANNOnly)
            {
                return null;
            }

            if (activeDivision == TldRuleDivision.ICANN &&
                this._tldRuleDivisionFilter == TldRuleDivisionFilter.PrivateOnly)
            {
                return null;
            }

            //Each line is only read up to the first whitespace
            for (var i = 0; i < line.Length; i++)
            {
                if (char.IsWhiteSpace(line[i]))
                {
                    line = line.Slice(0, i);
                    break;
                }
            }

            //Only a line with a rule requires a string
            return new TldRule(line.ToString(), activeDivision);
        }

        internal static FormatException CreateLineTooLongException()
        {
            return new FormatException($"Line is longer than {MaximumLineLength} characters");
        }
    }
}
