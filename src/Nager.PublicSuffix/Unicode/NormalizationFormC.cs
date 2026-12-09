using System;

namespace Nager.PublicSuffix.Unicode
{
    /// <summary>
    /// Unicode Normalization Form C (UAX #15) with the data of <see cref="NormalizationData"/>
    /// </summary>
    /// <remarks>
    /// The normalization of the runtime is not used: it depends on the Unicode version of the operating system
    /// and does nothing if the application runs in the globalization invariant mode.
    /// </remarks>
    internal static class NormalizationFormC
    {
        //The Hangul syllables are composed and decomposed by calculation (Unicode Standard, chapter 3.12)
        private const int SyllableBase = 0xAC00;
        private const int LeadingBase = 0x1100;
        private const int VowelBase = 0x1161;
        private const int TrailingBase = 0x11A7;
        private const int LeadingCount = 19;
        private const int VowelCount = 21;
        private const int TrailingCount = 28;
        private const int SyllableCount = LeadingCount * VowelCount * TrailingCount;

        //No code point below U+0300 has a combining class or is changed by a composition
        private const int FirstRelevantCodePoint = 0x300;

        private const int QuickCheckYes = 0;
        private const int QuickCheckMaybe = 1;
        private const int QuickCheckNo = 2;

        private const int NoComposite = -1;

        /// <summary>
        /// Gets the canonical combining class of the code point
        /// </summary>
        /// <param name="codePoint"></param>
        public static int GetCombiningClass(int codePoint)
        {
            if (codePoint < FirstRelevantCodePoint)
            {
                return 0;
            }

            return GetValue(codePoint) & 0xFF;
        }

        /// <summary>
        /// Checks if the text is in Normalization Form C
        /// </summary>
        /// <param name="text"></param>
        public static bool IsNormalized(string text)
        {
            var quickCheck = QuickCheck(text);
            if (quickCheck == QuickCheckMaybe)
            {
                return string.Equals(NormalizeSlow(text), text, StringComparison.Ordinal);
            }

            return quickCheck == QuickCheckYes;
        }

        /// <summary>
        /// Converts the text to Normalization Form C
        /// </summary>
        /// <param name="text"></param>
        /// <returns>The normalized text, the same instance if the text is already normalized</returns>
        public static string Normalize(string text)
        {
            if (QuickCheck(text) == QuickCheckYes)
            {
                return text;
            }

            var normalizedText = NormalizeSlow(text);

            return string.Equals(normalizedText, text, StringComparison.Ordinal) ? text : normalizedText;
        }

        /// <summary>
        /// The quick check of UAX #15, it recognizes most normalized texts without a conversion
        /// </summary>
        private static int QuickCheck(string text)
        {
            var result = QuickCheckYes;
            var lastCombiningClass = 0;
            var index = 0;

            while (index < text.Length)
            {
                if (text[index] < FirstRelevantCodePoint)
                {
                    lastCombiningClass = 0;
                    index++;
                    continue;
                }

                //A surrogate without its partner stays unchanged
                UnicodeTable.TryReadCodePoint(text, ref index, out var codePoint);

                var value = GetValue(codePoint);
                var combiningClass = value & 0xFF;
                var quickCheck = value >> 8;

                if (quickCheck == QuickCheckNo || (lastCombiningClass > combiningClass && combiningClass != 0))
                {
                    return QuickCheckNo;
                }

                if (quickCheck == QuickCheckMaybe)
                {
                    result = QuickCheckMaybe;
                }

                lastCombiningClass = combiningClass;
            }

            return result;
        }

        private static string NormalizeSlow(string text)
        {
            var codePointCount = 0;
            var index = 0;
            while (index < text.Length)
            {
                UnicodeTable.TryReadCodePoint(text, ref index, out var codePoint);
                codePointCount += Decompose(codePoint, Span<int>.Empty);
            }

            Span<int> codePoints = codePointCount <= 256 ? stackalloc int[256] : new int[codePointCount];
            Span<byte> combiningClasses = codePointCount <= 256 ? stackalloc byte[256] : new byte[codePointCount];

            //Canonical decomposition
            codePointCount = 0;
            index = 0;
            while (index < text.Length)
            {
                UnicodeTable.TryReadCodePoint(text, ref index, out var codePoint);
                codePointCount += Decompose(codePoint, codePoints.Slice(codePointCount));
            }

            for (var i = 0; i < codePointCount; i++)
            {
                combiningClasses[i] = (byte)GetCombiningClass(codePoints[i]);
            }

            //Canonical ordering, a combining mark moves in front of the marks with a higher combining class
            for (var i = 1; i < codePointCount; i++)
            {
                var combiningClass = combiningClasses[i];
                if (combiningClass == 0)
                {
                    continue;
                }

                var codePoint = codePoints[i];
                var position = i;

                while (position > 0 && combiningClasses[position - 1] > combiningClass)
                {
                    codePoints[position] = codePoints[position - 1];
                    combiningClasses[position] = combiningClasses[position - 1];
                    position--;
                }

                codePoints[position] = codePoint;
                combiningClasses[position] = combiningClass;
            }

            //Canonical composition
            if (codePointCount > 0)
            {
                var starterPosition = 0;
                var starter = codePoints[0];
                var composedCount = 1;

                //A combining mark at the start of the text is never composed
                var lastCombiningClass = combiningClasses[0] != 0 ? 256 : 0;

                for (var i = 1; i < codePointCount; i++)
                {
                    var codePoint = codePoints[i];
                    int combiningClass = combiningClasses[i];

                    //A mark between the starter and the code point blocks the composition if its combining class is not lower
                    var composite = Compose(starter, codePoint);
                    if (composite != NoComposite && (lastCombiningClass < combiningClass || lastCombiningClass == 0))
                    {
                        codePoints[starterPosition] = composite;
                        starter = composite;
                        continue;
                    }

                    if (combiningClass == 0)
                    {
                        starterPosition = composedCount;
                        starter = codePoint;
                    }

                    lastCombiningClass = combiningClass;
                    codePoints[composedCount++] = codePoint;
                }

                codePointCount = composedCount;
            }

            return Punycode.CodePointsToString(codePoints.Slice(0, codePointCount));
        }

        /// <summary>
        /// Writes the full canonical decomposition of the code point
        /// </summary>
        /// <param name="codePoint"></param>
        /// <param name="target">The target, if it is empty the code points are only counted</param>
        /// <returns>The number of code points of the decomposition</returns>
        private static int Decompose(int codePoint, Span<int> target)
        {
            var syllableIndex = codePoint - SyllableBase;
            if (syllableIndex >= 0 && syllableIndex < SyllableCount)
            {
                var trailingIndex = syllableIndex % TrailingCount;
                if (!target.IsEmpty)
                {
                    target[0] = LeadingBase + (syllableIndex / (VowelCount * TrailingCount));
                    target[1] = VowelBase + ((syllableIndex % (VowelCount * TrailingCount)) / TrailingCount);
                    if (trailingIndex != 0)
                    {
                        target[2] = TrailingBase + trailingIndex;
                    }
                }

                return trailingIndex != 0 ? 3 : 2;
            }

            var decompositionIndex = codePoint < 0xC0 ? -1 : Array.BinarySearch(NormalizationData.DecompositionCodePoints, codePoint);
            if (decompositionIndex < 0)
            {
                if (!target.IsEmpty)
                {
                    target[0] = codePoint;
                }

                return 1;
            }

            int offset = NormalizationData.DecompositionOffsets[decompositionIndex];
            int end = NormalizationData.DecompositionOffsets[decompositionIndex + 1];
            var count = 0;

            while (offset < end)
            {
                UnicodeTable.TryReadCodePoint(NormalizationData.DecompositionPool, ref offset, out var part);
                if (!target.IsEmpty)
                {
                    target[count] = part;
                }

                count++;
            }

            return count;
        }

        /// <summary>
        /// Gets the composite of two code points
        /// </summary>
        /// <returns>The composite or <see cref="NoComposite"/></returns>
        private static int Compose(int first, int second)
        {
            var leadingIndex = first - LeadingBase;
            if (leadingIndex >= 0 && leadingIndex < LeadingCount)
            {
                var vowelIndex = second - VowelBase;
                if (vowelIndex >= 0 && vowelIndex < VowelCount)
                {
                    return SyllableBase + (((leadingIndex * VowelCount) + vowelIndex) * TrailingCount);
                }

                return NoComposite;
            }

            var syllableIndex = first - SyllableBase;
            if (syllableIndex >= 0 && syllableIndex < SyllableCount && syllableIndex % TrailingCount == 0)
            {
                var trailingIndex = second - TrailingBase;
                if (trailingIndex > 0 && trailingIndex < TrailingCount)
                {
                    return first + trailingIndex;
                }

                return NoComposite;
            }

            if (second < FirstRelevantCodePoint)
            {
                return NoComposite;
            }

            var compositionIndex = Array.BinarySearch(NormalizationData.CompositionPairs, ((ulong)first << 32) | (uint)second);

            return compositionIndex < 0 ? NoComposite : NormalizationData.CompositionResults[compositionIndex];
        }

        private static int GetValue(int codePoint)
        {
            return NormalizationData.RangeValues[UnicodeTable.FindRange(NormalizationData.RangeStarts, codePoint)];
        }
    }
}
