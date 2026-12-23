using Nager.PublicSuffix.RuleProviders.CacheProviders;
using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Nager.PublicSuffix.UnitTest.Helpers
{
    /// <summary>
    /// The way the <see cref="InMemoryStreamingCacheProvider"/> reads the data it has to store
    /// </summary>
    public enum ReadMode
    {
        ReadToEnd,
        ReadLine,
        SingleCharacter,
        PeekAndRead,
        PeekAndBlock,
        PeekAndMemoryBlock,
        PeekAndSynchronousBlock,
        SmallBlocks,
        SynchronousBlocks,
        OnlyFirstBlock,
        Nothing
    }

    /// <summary>
    /// A streaming cache without expiration, it keeps its previous data if the reader fails
    /// </summary>
    public class InMemoryStreamingCacheProvider : IStreamingCacheProvider
    {
        private readonly ReadMode _readMode;

        public InMemoryStreamingCacheProvider(ReadMode readMode)
        {
            this._readMode = readMode;
        }

        /// <summary>
        /// The stored data, null if nothing is stored
        /// </summary>
        public string Data { get; private set; }

        /// <summary>
        /// The cache reads the data but fails to store it, like a full disk
        /// </summary>
        public bool FailOnWrite { get; set; }

        /// <summary>
        /// The time to live of the stored data is over, the data is still available via <see cref="GetReaderAsync"/>
        /// </summary>
        public bool IsExpired { get; set; }

        public Task<bool> IsCacheValidAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(this.Data != null && !this.IsExpired);
        }

        public Task<string> GetAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(this.Data);
        }

        public Task SetAsync(string data, CancellationToken cancellationToken = default)
        {
            this.Data = data;

            return Task.CompletedTask;
        }

        public Task<TextReader> GetReaderAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult<TextReader>(this.Data == null ? null : new StringReader(this.Data));
        }

        public async Task SetAsync(TextReader data, CancellationToken cancellationToken = default)
        {
            var builder = new StringBuilder();
            var buffer = new char[7];

            switch (this._readMode)
            {
                case ReadMode.ReadToEnd:
                    builder.Append(await data.ReadToEndAsync(cancellationToken));
                    break;

                case ReadMode.ReadLine:
                    string line;
                    while ((line = await data.ReadLineAsync(cancellationToken)) != null)
                    {
                        builder.AppendLine(line);
                    }

                    break;

                case ReadMode.SingleCharacter:
                    int character;
                    while ((character = data.Read()) >= 0)
                    {
                        builder.Append((char)character);
                    }

                    break;

                case ReadMode.PeekAndRead:
                    while (data.Peek() >= 0)
                    {
                        //A second peek must not consume a character
                        var peekedCharacter = data.Peek();
                        var readCharacter = data.Read();
                        if (peekedCharacter != readCharacter)
                        {
                            throw new InvalidDataException($"Peek {peekedCharacter} and Read {readCharacter} differ");
                        }

                        builder.Append((char)readCharacter);

                        //Mix the single character access with a block access
                        var blockLength = await data.ReadAsync(buffer, 0, 3);
                        builder.Append(buffer, 0, blockLength);
                    }

                    break;

                case ReadMode.PeekAndBlock:
                case ReadMode.PeekAndMemoryBlock:
                case ReadMode.PeekAndSynchronousBlock:
                    //A block read directly after a peek has to return the peeked character first, also at the end of the data
                    int peekedBlockLength;
                    do
                    {
                        data.Peek();

                        peekedBlockLength = this._readMode switch
                        {
                            ReadMode.PeekAndBlock => await data.ReadAsync(buffer, 0, buffer.Length),
                            ReadMode.PeekAndMemoryBlock => await data.ReadAsync(buffer.AsMemory(), cancellationToken),
                            _ => data.Read(buffer, 0, buffer.Length)
                        };

                        builder.Append(buffer, 0, peekedBlockLength);
                    }
                    while (peekedBlockLength > 0);

                    break;

                case ReadMode.SmallBlocks:
                    int charsRead;
                    while ((charsRead = await data.ReadAsync(buffer.AsMemory(), cancellationToken)) > 0)
                    {
                        builder.Append(buffer, 0, charsRead);

                        if (this.FailOnWrite)
                        {
                            throw new IOException("Disk full");
                        }
                    }

                    break;

                case ReadMode.SynchronousBlocks:
                    int syncCharsRead;
                    while ((syncCharsRead = data.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        builder.Append(buffer, 0, syncCharsRead);
                    }

                    break;

                case ReadMode.OnlyFirstBlock:
                    var firstBlockLength = await data.ReadAsync(buffer, 0, buffer.Length);
                    builder.Append(buffer, 0, firstBlockLength);
                    break;

                case ReadMode.Nothing:
                    break;
            }

            this.Data = builder.ToString();
        }
    }
}
