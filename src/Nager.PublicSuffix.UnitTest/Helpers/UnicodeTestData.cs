using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Nager.PublicSuffix.UnitTest.Helpers
{
    /// <summary>
    /// Reads the conformance tests of the Unicode Consortium that are bundled with the test project
    /// </summary>
    internal static class UnicodeTestData
    {
        /// <summary>
        /// The lines of a test file without comments, every line is split into its columns
        /// </summary>
        /// <param name="fileName">The name of the file in the directory <c>UnicodeData</c></param>
        public static IEnumerable<(int lineNumber, string[] columns)> ReadLines(string fileName)
        {
            var lineNumber = 0;

            foreach (var line in File.ReadLines(Path.Combine(AppContext.BaseDirectory, "UnicodeData", fileName), Encoding.UTF8))
            {
                lineNumber++;

                var commentIndex = line.IndexOf('#');
                var content = (commentIndex < 0 ? line : line.Substring(0, commentIndex)).Trim();
                if (content.Length == 0)
                {
                    continue;
                }

                yield return (lineNumber, content.Split(';').Select(x => x.Trim()).ToArray());
            }
        }

        /// <summary>
        /// Converts a list of code points like <c>0044 0307</c> to a string
        /// </summary>
        public static string CodePointsToString(string codePoints)
        {
            return string.Concat(codePoints
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(x => char.ConvertFromUtf32(int.Parse(x, NumberStyles.HexNumber, CultureInfo.InvariantCulture))));
        }

        /// <summary>
        /// Replaces the escape sequences <c>\uXXXX</c> and <c>\x{XXXX}</c>, a surrogate can be escaped without its partner
        /// </summary>
        public static string Unescape(string text)
        {
            return Regex.Replace(text, @"\\u([0-9A-Fa-f]{4})|\\x\{([0-9A-Fa-f]+)\}", match =>
            {
                var codePoint = int.Parse(match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

                return codePoint < 0x10000 ? ((char)codePoint).ToString() : char.ConvertFromUtf32(codePoint);
            });
        }

        /// <summary>
        /// Shows the characters outside of ASCII as escape sequences
        /// </summary>
        public static string Describe(string text)
        {
            if (text == null)
            {
                return "null";
            }

            var builder = new StringBuilder("\"");
            foreach (var character in text)
            {
                builder.Append(character >= 0x20 && character < 0x7F ? character.ToString() : $"\\u{(int)character:X4}");
            }

            return builder.Append('"').ToString();
        }
    }
}
