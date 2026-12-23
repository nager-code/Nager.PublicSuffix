using Nager.PublicSuffix.DomainNormalizers;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace Nager.PublicSuffix.Unicode
{
    /// <summary>
    /// Unicode IDNA Compatibility Processing (UTS #46), the conversion of a domain to its canonical form
    /// </summary>
    /// <remarks>
    /// The processing is the one of a browser (nontransitional, CheckBidi and CheckJoiners are on, CheckHyphens and UseSTD3ASCIIRules are off).
    /// It uses only the tables of this library, the result does not depend on the operating system or its Unicode version.
    /// </remarks>
    internal static class IdnaProcessor
    {
        private const int ZeroWidthNonJoiner = 0x200C;
        private const int ZeroWidthJoiner = 0x200D;
        private const int ViramaCombiningClass = 9;

        /// <summary>
        /// Maps, normalizes and validates the domain
        /// </summary>
        /// <param name="domain">The domain</param>
        /// <param name="mappedDomain">
        /// The mapped domain in the notation of the input, a label in punycode stays in punycode (<c>xn--mnchen-3ya.de</c>)
        /// </param>
        /// <param name="labels">The labels of the mapped domain in Unicode and in reverse order (<c>de</c>, <c>münchen</c>)</param>
        /// <returns>False if the domain is not valid</returns>
        public static bool TryProcess(
            string domain,
            [NotNullWhen(true)] out string? mappedDomain,
            [NotNullWhen(true)] out List<string>? labels)
        {
            mappedDomain = null;
            labels = null;

            if (!TryMap(domain, out var mapped, out var isAscii))
            {
                return false;
            }

            if (isAscii)
            {
                //Without an encoded label nothing has to be validated
                if (mapped.IndexOf(Punycode.Prefix, StringComparison.Ordinal) < 0)
                {
                    mappedDomain = mapped;
                    labels = DomainNormalizerHelper.SplitIntoLabelsInReverseOrder(mapped);
                    return true;
                }
            }
            else
            {
                mapped = NormalizationFormC.Normalize(mapped);
            }

            var unicodeLabels = DomainNormalizerHelper.SplitIntoLabelsInReverseOrder(mapped);
            var isBidiDomain = false;

            for (var i = 0; i < unicodeLabels.Count; i++)
            {
                var label = unicodeLabels[i];

                if (label.StartsWith(Punycode.Prefix, StringComparison.Ordinal))
                {
                    if (!TryDecode(label, out var decodedLabel))
                    {
                        return false;
                    }

                    label = decodedLabel;
                    unicodeLabels[i] = decodedLabel;
                }

                if (!IsValidLabel(label, ref isBidiDomain))
                {
                    return false;
                }
            }

            //A domain with a right-to-left label is a bidi domain, the bidi rule then applies to all its labels
            if (isBidiDomain)
            {
                foreach (var label in unicodeLabels)
                {
                    if (!SatisfiesBidiRule(label))
                    {
                        return false;
                    }
                }
            }

            mappedDomain = mapped;
            labels = unicodeLabels;
            return true;
        }

        /// <summary>
        /// The mapping of UTS #46: upper case becomes lower case, a character is replaced by its mapping or removed
        /// </summary>
        /// <returns>False if the domain contains a character that is not allowed</returns>
        private static bool TryMap(string domain, out string mappedDomain, out bool isAscii)
        {
            mappedDomain = domain;
            isAscii = true;

            var hasUpperCase = false;
            foreach (var character in domain)
            {
                if (character >= 0x80)
                {
                    isAscii = false;
                    break;
                }

                if (character >= 'A' && character <= 'Z')
                {
                    hasUpperCase = true;
                }
            }

            if (isAscii)
            {
                if (hasUpperCase)
                {
                    mappedDomain = domain.ToLowerInvariant();
                }

                return true;
            }

            //Most domains are already mapped, the copy is only created with the first change
            StringBuilder? builder = null;
            var index = 0;

            while (index < domain.Length)
            {
                var start = index;
                var character = domain[index];

                if (character < 0x80)
                {
                    index++;

                    if (character >= 'A' && character <= 'Z')
                    {
                        builder ??= CreateBuilder(domain, start);
                        builder.Append((char)(character | 0x20));
                        continue;
                    }

                    builder?.Append(character);
                    continue;
                }

                if (!UnicodeTable.TryReadCodePoint(domain, ref index, out var codePoint))
                {
                    return false;
                }

                var value = IdnaTable.GetValue(codePoint);
                switch (IdnaTable.GetStatus(value))
                {
                    case IdnaTable.Valid:
                    case IdnaTable.Deviation:
                        builder?.Append(domain, start, index - start);
                        break;
                    case IdnaTable.Mapped:
                        builder ??= CreateBuilder(domain, start);
                        IdnaTable.AppendMapping(value, builder);
                        break;
                    case IdnaTable.Ignored:
                        builder ??= CreateBuilder(domain, start);
                        break;
                    default:
                        return false;
                }
            }

            if (builder is not null)
            {
                mappedDomain = builder.ToString();
            }

            return true;
        }

        private static StringBuilder CreateBuilder(string domain, int length)
        {
            return new StringBuilder(domain, 0, length, domain.Length + 16);
        }

        /// <summary>
        /// Decodes a label in punycode and applies the checks of UTS #46 that are only required for such a label
        /// </summary>
        private static bool TryDecode(string label, out string decodedLabel)
        {
            decodedLabel = string.Empty;

            if (!UnicodeTable.IsAscii(label))
            {
                return false;
            }

            if (!Punycode.TryDecode(label, Punycode.Prefix.Length, label.Length - Punycode.Prefix.Length, out var decoded))
            {
                return false;
            }

            //Punycode is only used for a label with characters outside of ASCII
            if (decoded.Length == 0 || UnicodeTable.IsAscii(decoded))
            {
                return false;
            }

            if (decoded.StartsWith(Punycode.Prefix, StringComparison.Ordinal))
            {
                return false;
            }

            //An encoded label is not mapped, it must contain the canonical form (its code points are checked like those of every label)
            if (!NormalizationFormC.IsNormalized(decoded))
            {
                return false;
            }

            decodedLabel = decoded;
            return true;
        }

        /// <summary>
        /// The validity criteria of UTS #46 for a label in Unicode
        /// </summary>
        private static bool IsValidLabel(string label, ref bool isBidiDomain)
        {
            var index = 0;

            while (index < label.Length)
            {
                var start = index;

                //All ASCII characters are valid here, upper case is already mapped and the domain normalizer checks the other characters
                if (label[index] < 0x80)
                {
                    index++;
                    continue;
                }

                if (!UnicodeTable.TryReadCodePoint(label, ref index, out var codePoint))
                {
                    return false;
                }

                var value = IdnaTable.GetValue(codePoint);
                if (!IdnaTable.IsValid(value))
                {
                    return false;
                }

                if (start == 0 && IdnaTable.IsMark(value))
                {
                    return false;
                }

                if ((codePoint == ZeroWidthNonJoiner || codePoint == ZeroWidthJoiner) && !SatisfiesJoinerRule(label, start, index, codePoint))
                {
                    return false;
                }

                var bidiClass = IdnaTable.GetBidiClass(value);
                if (bidiClass == BidiClass.RightToLeft || bidiClass == BidiClass.ArabicLetter || bidiClass == BidiClass.ArabicNumber)
                {
                    isBidiDomain = true;
                }
            }

            return true;
        }

        /// <summary>
        /// The rules of IDNA2008 for the zero width joiner and the zero width non-joiner (RFC 5892, appendix A.1 and A.2)
        /// </summary>
        /// <param name="label"></param>
        /// <param name="start">The index of the joiner</param>
        /// <param name="end">The index after the joiner</param>
        /// <param name="joiner"></param>
        private static bool SatisfiesJoinerRule(string label, int start, int end, int joiner)
        {
            if (start == 0)
            {
                return false;
            }

            //Both are allowed after a virama, they select the form of a conjunct of an Indic script
            var previousIndex = start;
            if (NormalizationFormC.GetCombiningClass(ReadPreviousCodePoint(label, ref previousIndex)) == ViramaCombiningClass)
            {
                return true;
            }

            if (joiner == ZeroWidthJoiner)
            {
                return false;
            }

            //The non-joiner is also allowed between two joining characters, for example of the Arabic script.
            //Transparent characters (marks) between them are skipped.
            var index = start;
            var hasJoiningCharacterBefore = false;
            while (index > 0)
            {
                var joiningType = IdnaTable.GetJoiningType(IdnaTable.GetValue(ReadPreviousCodePoint(label, ref index)));
                if (joiningType == JoiningType.Transparent)
                {
                    continue;
                }

                hasJoiningCharacterBefore = joiningType == JoiningType.LeftJoining || joiningType == JoiningType.DualJoining;
                break;
            }

            if (!hasJoiningCharacterBefore)
            {
                return false;
            }

            index = end;
            while (index < label.Length)
            {
                UnicodeTable.TryReadCodePoint(label, ref index, out var codePoint);

                var joiningType = IdnaTable.GetJoiningType(IdnaTable.GetValue(codePoint));
                if (joiningType == JoiningType.Transparent)
                {
                    continue;
                }

                return joiningType == JoiningType.RightJoining || joiningType == JoiningType.DualJoining;
            }

            return false;
        }

        /// <summary>
        /// The bidi rule of IDNA2008 (RFC 5893, section 2)
        /// </summary>
        private static bool SatisfiesBidiRule(string label)
        {
            if (label.Length == 0)
            {
                return true;
            }

            var index = 0;
            var isRightToLeftLabel = false;
            var hasEuropeanNumber = false;
            var hasArabicNumber = false;
            var lastBidiClass = BidiClass.Other;

            while (index < label.Length)
            {
                var isFirst = index == 0;
                UnicodeTable.TryReadCodePoint(label, ref index, out var codePoint);

                var bidiClass = IdnaTable.GetBidiClass(IdnaTable.GetValue(codePoint));

                if (isFirst)
                {
                    //Rule 1: the first character decides the direction of the label
                    if (bidiClass == BidiClass.RightToLeft || bidiClass == BidiClass.ArabicLetter)
                    {
                        isRightToLeftLabel = true;
                    }
                    else if (bidiClass != BidiClass.LeftToRight)
                    {
                        return false;
                    }
                }

                switch (bidiClass)
                {
                    case BidiClass.RightToLeft:
                    case BidiClass.ArabicLetter:
                        //Rule 5
                        if (!isRightToLeftLabel)
                        {
                            return false;
                        }

                        break;
                    case BidiClass.ArabicNumber:
                        if (!isRightToLeftLabel)
                        {
                            return false;
                        }

                        hasArabicNumber = true;
                        break;
                    case BidiClass.LeftToRight:
                        //Rule 2
                        if (isRightToLeftLabel)
                        {
                            return false;
                        }

                        break;
                    case BidiClass.EuropeanNumber:
                        hasEuropeanNumber = true;
                        break;
                    case BidiClass.EuropeanSeparator:
                    case BidiClass.CommonSeparator:
                    case BidiClass.EuropeanTerminator:
                    case BidiClass.OtherNeutral:
                    case BidiClass.BoundaryNeutral:
                    case BidiClass.NonspacingMark:
                        break;
                    default:
                        return false;
                }

                if (bidiClass != BidiClass.NonspacingMark)
                {
                    lastBidiClass = bidiClass;
                }
            }

            if (isRightToLeftLabel)
            {
                //Rule 4
                if (hasEuropeanNumber && hasArabicNumber)
                {
                    return false;
                }

                //Rule 3
                return lastBidiClass == BidiClass.RightToLeft ||
                    lastBidiClass == BidiClass.ArabicLetter ||
                    lastBidiClass == BidiClass.EuropeanNumber ||
                    lastBidiClass == BidiClass.ArabicNumber;
            }

            //Rule 6
            return lastBidiClass == BidiClass.LeftToRight || lastBidiClass == BidiClass.EuropeanNumber;
        }

        private static int ReadPreviousCodePoint(string text, ref int index)
        {
            index--;

            var character = text[index];
            if (char.IsLowSurrogate(character) && index > 0 && char.IsHighSurrogate(text[index - 1]))
            {
                index--;
                return char.ConvertToUtf32(text[index], character);
            }

            return character;
        }
    }
}
