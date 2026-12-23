using System;
using System.Text;

namespace Nager.PublicSuffix.Unicode
{
    /// <summary>
    /// Punycode (RFC 3492), the encoding of a label with characters outside of ASCII (<c>xn--mnchen-3ya</c> for <c>münchen</c>)
    /// </summary>
    internal static class Punycode
    {
        /// <summary>The prefix of an encoded label</summary>
        public const string Prefix = "xn--";

        private const int Base = 36;
        private const int MinimumThreshold = 1;
        private const int MaximumThreshold = 26;
        private const int Skew = 38;
        private const int Damp = 700;
        private const int InitialBias = 72;
        private const int InitialCodePoint = 0x80;
        private const char Delimiter = '-';

        /// <summary>
        /// Decodes an encoded label
        /// </summary>
        /// <param name="text">The text with the label</param>
        /// <param name="start">The index of the first character after the prefix</param>
        /// <param name="length">The length of the label without the prefix</param>
        /// <param name="label">The decoded label</param>
        /// <returns>False if the label is not valid punycode</returns>
        public static bool TryDecode(string text, int start, int length, out string label)
        {
            label = string.Empty;

            //The decoded label never has more code points than the encoded label has characters
            Span<int> codePoints = length <= 256 ? stackalloc int[256] : new int[length];
            var codePointCount = 0;

            //The characters in front of the last delimiter are the ASCII characters of the label
            var basicLength = 0;
            for (var i = start + length - 1; i >= start; i--)
            {
                if (text[i] == Delimiter)
                {
                    basicLength = i - start;
                    break;
                }
            }

            for (var i = 0; i < basicLength; i++)
            {
                var character = text[start + i];
                if (character >= InitialCodePoint)
                {
                    return false;
                }

                codePoints[codePointCount++] = character;
            }

            var codePoint = InitialCodePoint;
            var position = 0;
            var bias = InitialBias;
            var end = start + length;
            var index = basicLength > 0 ? start + basicLength + 1 : start;

            while (index < end)
            {
                var previousPosition = position;
                var weight = 1;

                for (var k = Base; ; k += Base)
                {
                    if (index >= end)
                    {
                        return false;
                    }

                    var digit = GetDigit(text[index++]);
                    if (digit < 0 || digit > (int.MaxValue - position) / weight)
                    {
                        return false;
                    }

                    position += digit * weight;

                    var threshold = k <= bias ? MinimumThreshold : k >= bias + MaximumThreshold ? MaximumThreshold : k - bias;
                    if (digit < threshold)
                    {
                        break;
                    }

                    if (weight > int.MaxValue / (Base - threshold))
                    {
                        return false;
                    }

                    weight *= Base - threshold;
                }

                var newCodePointCount = codePointCount + 1;
                bias = Adapt(position - previousPosition, newCodePointCount, previousPosition == 0);

                if (position / newCodePointCount > int.MaxValue - codePoint)
                {
                    return false;
                }

                codePoint += position / newCodePointCount;
                position %= newCodePointCount;

                if (codePoint > 0x10FFFF || (codePoint >= 0xD800 && codePoint <= 0xDFFF))
                {
                    return false;
                }

                codePoints.Slice(position, codePointCount - position).CopyTo(codePoints.Slice(position + 1));
                codePoints[position] = codePoint;
                codePointCount = newCodePointCount;
                position++;
            }

            label = CodePointsToString(codePoints.Slice(0, codePointCount));
            return true;
        }

        /// <summary>
        /// Encodes a label, the result has no prefix (<c>mnchen-3ya</c> for <c>münchen</c>)
        /// </summary>
        /// <remarks>
        /// The domain normalizer only decodes, the encoding is used to check the length of a label in the ACE form.
        /// A label of a domain has at most 253 characters, the differences of the encoding stay far below the limit of an int.
        /// </remarks>
        /// <param name="label">The label in Unicode, a surrogate pair is one code point</param>
        /// <returns>The encoded label without the prefix <c>xn--</c></returns>
        public static string Encode(string label)
        {
            Span<int> codePoints = label.Length <= 256 ? stackalloc int[256] : new int[label.Length];
            var codePointCount = 0;

            for (var i = 0; i < label.Length; i++)
            {
                if (char.IsHighSurrogate(label[i]) && i + 1 < label.Length && char.IsLowSurrogate(label[i + 1]))
                {
                    codePoints[codePointCount++] = char.ConvertToUtf32(label[i], label[i + 1]);
                    i++;
                    continue;
                }

                codePoints[codePointCount++] = label[i];
            }

            codePoints = codePoints.Slice(0, codePointCount);

            //The ASCII characters of the label are written first, in their order and followed by the delimiter
            var output = new StringBuilder(label.Length + 8);
            foreach (var codePoint in codePoints)
            {
                if (codePoint < InitialCodePoint)
                {
                    output.Append((char)codePoint);
                }
            }

            var basicLength = output.Length;
            var handledCount = basicLength;
            if (basicLength > 0)
            {
                output.Append(Delimiter);
            }

            var currentCodePoint = InitialCodePoint;
            var delta = 0;
            var bias = InitialBias;

            while (handledCount < codePointCount)
            {
                //The smallest code point that is not encoded yet
                var nextCodePoint = int.MaxValue;
                foreach (var codePoint in codePoints)
                {
                    if (codePoint >= currentCodePoint && codePoint < nextCodePoint)
                    {
                        nextCodePoint = codePoint;
                    }
                }

                delta += (nextCodePoint - currentCodePoint) * (handledCount + 1);
                currentCodePoint = nextCodePoint;

                foreach (var codePoint in codePoints)
                {
                    if (codePoint < currentCodePoint)
                    {
                        delta++;
                    }

                    if (codePoint != currentCodePoint)
                    {
                        continue;
                    }

                    var remainder = delta;
                    for (var k = Base; ; k += Base)
                    {
                        var threshold = k <= bias ? MinimumThreshold : k >= bias + MaximumThreshold ? MaximumThreshold : k - bias;
                        if (remainder < threshold)
                        {
                            break;
                        }

                        output.Append(GetCharacter(threshold + ((remainder - threshold) % (Base - threshold))));
                        remainder = (remainder - threshold) / (Base - threshold);
                    }

                    output.Append(GetCharacter(remainder));
                    bias = Adapt(delta, handledCount + 1, handledCount == basicLength);
                    delta = 0;
                    handledCount++;
                }

                delta++;
                currentCodePoint++;
            }

            return output.ToString();
        }

        /// <summary>
        /// Converts code points to a string
        /// </summary>
        /// <param name="codePoints"></param>
        public static string CodePointsToString(ReadOnlySpan<int> codePoints)
        {
            Span<char> characters = codePoints.Length <= 128 ? stackalloc char[256] : new char[codePoints.Length * 2];
            var length = 0;

            foreach (var codePoint in codePoints)
            {
                if (codePoint < 0x10000)
                {
                    characters[length++] = (char)codePoint;
                    continue;
                }

                characters[length++] = (char)(0xD800 + ((codePoint - 0x10000) >> 10));
                characters[length++] = (char)(0xDC00 + ((codePoint - 0x10000) & 0x3FF));
            }

            return characters.Slice(0, length).ToString();
        }

        private static int GetDigit(char character)
        {
            if (character >= 'a' && character <= 'z')
            {
                return character - 'a';
            }

            if (character >= 'A' && character <= 'Z')
            {
                return character - 'A';
            }

            if (character >= '0' && character <= '9')
            {
                return character - '0' + 26;
            }

            return -1;
        }

        private static char GetCharacter(int digit)
        {
            return (char)(digit < 26 ? 'a' + digit : '0' + digit - 26);
        }

        private static int Adapt(int delta, int codePointCount, bool firstTime)
        {
            delta = firstTime ? delta / Damp : delta / 2;
            delta += delta / codePointCount;

            var k = 0;
            while (delta > ((Base - MinimumThreshold) * MaximumThreshold) / 2)
            {
                delta /= Base - MinimumThreshold;
                k += Base;
            }

            return k + (((Base - MinimumThreshold + 1) * delta) / (delta + Skew));
        }
    }
}
