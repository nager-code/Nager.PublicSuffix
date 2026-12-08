using Nager.PublicSuffix.Extensions;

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
            if (domain.IndexOfAny([IdeographicFullStop, FullwidthFullStop, HalfwidthIdeographicFullStop]) < 0)
            {
                return domain;
            }

            return domain
                .Replace(IdeographicFullStop, '.')
                .Replace(FullwidthFullStop, '.')
                .Replace(HalfwidthIdeographicFullStop, '.');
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
