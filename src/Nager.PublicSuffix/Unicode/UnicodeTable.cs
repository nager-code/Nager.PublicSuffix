namespace Nager.PublicSuffix.Unicode
{
    /// <summary>
    /// Search in a table that stores the properties of the code points as ranges
    /// </summary>
    internal static class UnicodeTable
    {
        /// <summary>
        /// Finds the range of the code point
        /// </summary>
        /// <param name="rangeStarts">The first code point of every range in ascending order, the first range starts at 0</param>
        /// <param name="codePoint"></param>
        /// <returns>The index of the range</returns>
        public static int FindRange(int[] rangeStarts, int codePoint)
        {
            var low = 0;
            var high = rangeStarts.Length - 1;

            while (low < high)
            {
                var middle = (low + high + 1) >> 1;
                if (rangeStarts[middle] <= codePoint)
                {
                    low = middle;
                }
                else
                {
                    high = middle - 1;
                }
            }

            return low;
        }

        /// <summary>
        /// Checks if the text contains only characters of ASCII
        /// </summary>
        /// <param name="text"></param>
        public static bool IsAscii(string text)
        {
            foreach (var character in text)
            {
                if (character >= 0x80)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Reads the code point at the index of the text
        /// </summary>
        /// <param name="text"></param>
        /// <param name="index">The index of the code point, afterwards the index of the next code point</param>
        /// <param name="codePoint"></param>
        /// <returns>False if the text contains a surrogate without its partner at the index</returns>
        public static bool TryReadCodePoint(string text, ref int index, out int codePoint)
        {
            var character = text[index];
            if (!char.IsSurrogate(character))
            {
                codePoint = character;
                index++;
                return true;
            }

            if (char.IsHighSurrogate(character) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
            {
                codePoint = char.ConvertToUtf32(character, text[index + 1]);
                index += 2;
                return true;
            }

            codePoint = character;
            index++;
            return false;
        }
    }
}
