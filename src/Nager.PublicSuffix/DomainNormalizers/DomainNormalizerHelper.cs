using Nager.PublicSuffix.Extensions;
using Nager.PublicSuffix.Unicode;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace Nager.PublicSuffix.DomainNormalizers
{
    /// <summary>
    /// Checks and conversions of the <see cref="DomainNormalizer"/> and the <see cref="DomainParser"/>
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

        /// <summary>
        /// The maximum length of a label in the DNS, a label in punycode is counted with its prefix <c>xn--</c>
        /// </summary>
        public const int MaximumLabelLength = 63;

        private static readonly char[] UnicodeLabelSeparators = [IdeographicFullStop, FullwidthFullStop, HalfwidthIdeographicFullStop];

        //The characters that end the authority of an uri, the Uri class handles a backslash like a slash
        private static readonly char[] AuthorityEndCharacters = ['/', '\\', '?', '#'];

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
        /// Reads the host of an uri as it is written in the uri
        /// </summary>
        /// <remarks>
        /// The Uri class changes a host with characters outside of ASCII. It removes the control characters for the text direction
        /// and it normalizes the host if the operating system provides the Unicode data (ICU), the result depends on the system.
        /// IDNA maps the characters before it normalizes them, for some hosts the other order gives another domain.
        /// The host is therefore read from the original text of the uri, the Uri class only decides where the host is.
        /// </remarks>
        /// <param name="uri">An absolute uri</param>
        /// <param name="host">The host, with a character outside of ASCII in the notation of the original text</param>
        /// <returns>False if the host cannot be read from the original text</returns>
        public static bool TryGetHost(Uri uri, [NotNullWhen(true)] out string? host)
        {
            host = uri.Host;

            //Of an uri in ASCII the Uri class changes only the case of the host
            var originalText = uri.OriginalString;
            if (UnicodeTable.IsAscii(originalText))
            {
                return true;
            }

            var schemeEnd = originalText.IndexOf(':');
            if (schemeEnd < 0 || string.CompareOrdinal(originalText, schemeEnd, "://", 0, 3) != 0)
            {
                //An uri without authority (mailto:user@example.com), the position of the host is not known.
                //The host of the Uri class is used if the Uri class had no reason to change it.
                if (ContainsBidiControlCharacter(originalText, 0, originalText.Length) || !NormalizationFormC.IsNormalized(originalText))
                {
                    host = null;
                    return false;
                }

                return true;
            }

            var start = schemeEnd + 3;
            var end = originalText.IndexOfAny(AuthorityEndCharacters, start);
            if (end < 0)
            {
                //The Uri class ignores whitespace at the end of the text
                end = originalText.Length;
                while (end > start && IsUriWhitespace(originalText[end - 1]))
                {
                    end--;
                }
            }

            //The user information ends with the last at sign, the port starts with the last colon
            for (var i = end - 1; i >= start; i--)
            {
                if (originalText[i] == '@')
                {
                    start = i + 1;
                    break;
                }
            }

            for (var i = end - 1; i >= start; i--)
            {
                var character = originalText[i];
                if (character == ':')
                {
                    end = i;
                    break;
                }

                if (character < '0' || character > '9')
                {
                    break;
                }
            }

            //The Uri class is the reference for the structure of an uri, it must find the host at the same position.
            //Only characters of ASCII separate the parts of an uri and the Uri class does not change a host in ASCII,
            //the positions are compared in a copy of the text without the other characters.
            var asciiText = ReplaceNonAsciiCharacters(originalText);
            if (!Uri.TryCreate(asciiText, UriKind.Absolute, out var asciiUri) ||
                asciiUri.Host.Length != end - start ||
                string.Compare(asciiUri.Host, 0, asciiText, start, end - start, StringComparison.OrdinalIgnoreCase) != 0)
            {
                host = null;
                return false;
            }

            host = originalText.Substring(start, end - start);
            return true;
        }

        private static bool IsUriWhitespace(char character)
        {
            return character == ' ' || character == '\t' || character == '\n' || character == '\r';
        }

        /// <summary>
        /// Checks for the characters that the Uri class removes from a host, the marks and the embedding controls for the text direction
        /// </summary>
        private static bool ContainsBidiControlCharacter(string text, int start, int end)
        {
            for (var i = start; i < end; i++)
            {
                var character = text[i];
                if (character == '\u200E' || character == '\u200F' || (character >= '\u202A' && character <= '\u202E'))
                {
                    return true;
                }
            }

            return false;
        }

        private static string ReplaceNonAsciiCharacters(string text)
        {
            var characters = text.ToCharArray();
            for (var i = 0; i < characters.Length; i++)
            {
                if (characters[i] >= 0x80)
                {
                    characters[i] = 'x';
                }
            }

            return new string(characters);
        }

        /// <summary>
        /// Converts the domain to its canonical form with the mapping of IDNA (UTS #46)
        /// </summary>
        /// <param name="domain">A domain without trailing dot that contains only characters that are valid in a label and full stops</param>
        /// <param name="mappedDomain">
        /// The mapped domain in the notation of the input, a label in punycode stays in punycode (<c>xn--mnchen-3ya.de</c>)
        /// </param>
        /// <param name="labels">The labels of the mapped domain in Unicode and in reverse order (<c>de</c>, <c>münchen</c>)</param>
        /// <returns>False if the domain is not valid</returns>
        public static bool TryMapDomain(
            string domain,
            [NotNullWhen(true)] out string? mappedDomain,
            [NotNullWhen(true)] out List<string>? labels)
        {
            if (!IdnaProcessor.TryProcess(domain, out mappedDomain, out labels))
            {
                return false;
            }

            if (ReferenceEquals(mappedDomain, domain))
            {
                return true;
            }

            //A mapping can create a character that is not valid in a label, for example a space or a question mark
            if (mappedDomain.Length > MaximumDomainLength || !ContainsOnlyLabelCharacters(mappedDomain))
            {
                mappedDomain = null;
                labels = null;
                return false;
            }

            return true;
        }

        /// <summary>
        /// Checks the length limits of the DNS: a label has at most 63 characters and the domain at most 253 characters,
        /// both in the ACE form in which a label with characters outside of ASCII is written in punycode (<c>xn--mnchen-3ya</c>)
        /// </summary>
        /// <remarks>
        /// A label in Unicode can be much shorter than in the ACE form, <c>食狮</c> has 2 characters and <c>xn--85x722f</c> has 11.
        /// </remarks>
        /// <param name="labels">The labels of the mapped domain in Unicode, as <see cref="TryMapDomain"/> returns them</param>
        /// <returns>False if a label or the domain is too long for the DNS</returns>
        public static bool IsWithinDnsLengthLimits(List<string> labels)
        {
            //The labels are separated by dots
            var domainLength = labels.Count - 1;

            foreach (var label in labels)
            {
                var labelLength = UnicodeTable.IsAscii(label)
                    ? label.Length
                    : Punycode.Prefix.Length + Punycode.Encode(label).Length;

                if (labelLength > MaximumLabelLength)
                {
                    return false;
                }

                domainLength += labelLength;
            }

            return domainLength <= MaximumDomainLength;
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
