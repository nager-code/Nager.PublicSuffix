using Nager.PublicSuffix.Extensions;
using System.Collections.Generic;

namespace Nager.PublicSuffix.DomainNormalizers
{
    /// <summary>
    /// Checks and conversions that are the same for all domain normalizers
    /// </summary>
    internal static class DomainNormalizerHelper
    {
        //IDNA defines these characters as label separators, an input method for Chinese or Japanese writes them instead of a full stop
        private const char IdeographicFullStop = '\u3002';
        private const char FullwidthFullStop = '\uff0e';
        private const char HalfwidthIdeographicFullStop = '\uff61';

        /// <summary>
        /// The maximum length of a domain without the trailing dot, a domain name of the DNS has at most 253 characters
        /// </summary>
        /// <remarks>
        /// The limit protects against very long inputs, the time for the conversion of an internationalized domain name
        /// grows faster than its length.
        /// </remarks>
        public const int MaximumDomainLength = 253;

        private static readonly char[] UnicodeLabelSeparators = [IdeographicFullStop, FullwidthFullStop, HalfwidthIdeographicFullStop];

        /// <summary>
        /// Checks if the character separates two labels, a full stop or one of the label separators of IDNA
        /// </summary>
        /// <param name="character"></param>
        /// <returns>True if the character is a label separator</returns>
        public static bool IsLabelSeparator(char character)
        {
            return character == '.' ||
                character == IdeographicFullStop ||
                character == FullwidthFullStop ||
                character == HalfwidthIdeographicFullStop;
        }

        /// <summary>
        /// Replaces the label separators of IDNA (<c>。</c>, <c>．</c> and <c>｡</c>) with a full stop
        /// </summary>
        /// <param name="domain"></param>
        /// <returns>The domain with <c>.</c> as only label separator</returns>
        public static string ReplaceUnicodeLabelSeparators(string domain)
        {
            if (domain.IndexOfAny(UnicodeLabelSeparators) < 0)
            {
                return domain;
            }

            return domain
                .Replace(IdeographicFullStop, '.')
                .Replace(FullwidthFullStop, '.')
                .Replace(HalfwidthIdeographicFullStop, '.');
        }

        /// <summary>
        /// Splits the domain at the dots into its labels, the labels are returned in reverse order (<c>com</c>, <c>example</c>, <c>www</c>)
        /// </summary>
        /// <remarks>An empty label is part of the result (<c>sub..example.com</c>), an empty domain gives one empty label.</remarks>
        /// <param name="domain"></param>
        /// <returns>The labels of the domain, the label of the top level domain first</returns>
        public static List<string> SplitIntoLabelsInReverseOrder(string domain)
        {
            var labelCount = 1;
            for (var i = 0; i < domain.Length; i++)
            {
                if (domain[i] == '.')
                {
                    labelCount++;
                }
            }

            var labels = new List<string>(labelCount);

            var labelEnd = domain.Length;
            for (var i = domain.Length - 1; i >= 0; i--)
            {
                if (domain[i] == '.')
                {
                    labels.Add(domain.Substring(i + 1, labelEnd - i - 1));
                    labelEnd = i;
                }
            }

            labels.Add(domain.Substring(0, labelEnd));

            return labels;
        }

        /// <summary>
        /// Removes the trailing dot of a fully qualified domain name (<c>example.com.</c>).
        /// Only one dot is removed, a second dot is an empty label (<c>example.com..</c>).
        /// </summary>
        /// <param name="domain"></param>
        /// <returns>The domain without the trailing dot</returns>
        public static string RemoveTrailingDot(string domain)
        {
            if (domain.Length > 0 && domain[domain.Length - 1] == '.')
            {
                return domain.Substring(0, domain.Length - 1);
            }

            return domain;
        }

        /// <summary>
        /// Checks if the domain consists only of labels and full stops,
        /// an url, a host with port or path, an email address or a wildcard is not a domain
        /// </summary>
        /// <param name="domain"></param>
        /// <returns>True if the domain contains only characters that are valid in a label and full stops</returns>
        public static bool ContainsOnlyLabelCharacters(string domain)
        {
            for (var i = 0; i < domain.Length; i++)
            {
                var character = domain[i];
                if (character == '.')
                {
                    continue;
                }

                if (char.IsSurrogate(character))
                {
                    //A surrogate is only valid as pair
                    if (!char.IsHighSurrogate(character) || i + 1 == domain.Length || !char.IsLowSurrogate(domain[i + 1]))
                    {
                        return false;
                    }

                    i++;
                    continue;
                }

                if (!character.IsValidLabelCharacter())
                {
                    return false;
                }
            }

            return true;
        }
    }
}
