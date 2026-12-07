using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace Nager.PublicSuffix.UnitTest.Helpers
{
    /// <summary>
    /// Reads the official test vectors of the Public Suffix List project<para />
    /// https://github.com/publicsuffix/list/blob/main/tests/test_psl.txt
    /// </summary>
    /// <remarks>
    /// The file is bundled unmodified, every <c>checkPublicSuffix(domain, registrableDomain)</c> line is one test vector.
    /// To update the vectors just replace the file.
    /// </remarks>
    internal static class PublicSuffixTestVectors
    {
        /// <summary>
        /// File name of the bundled test vectors
        /// </summary>
        public const string FileName = "test_psl.txt";

        private static readonly Regex VectorRegex = new Regex(
            @"^checkPublicSuffix\((?:null|'(?<domain>[^']*)'),\s*(?:null|'(?<registrableDomain>[^']*)')\);$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        /// <summary>
        /// All test vectors of the file as (domain, expected registrable domain), a <c>null</c> in the file is a <c>null</c> here
        /// </summary>
        public static IEnumerable<(string domain, string registrableDomain)> Load()
        {
            var filePath = Path.Combine(AppContext.BaseDirectory, FileName);
            var lineNumber = 0;

            foreach (var rawLine in File.ReadLines(filePath))
            {
                lineNumber++;

                var line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal))
                {
                    continue;
                }

                var match = VectorRegex.Match(line);
                if (!match.Success)
                {
                    //Fail loudly, otherwise a format change of the file would silently remove test vectors
                    throw new FormatException($"{FileName} line {lineNumber} is not a checkPublicSuffix vector: {line}");
                }

                var domain = match.Groups["domain"];
                var registrableDomain = match.Groups["registrableDomain"];

                yield return (
                    domain.Success ? domain.Value : null,
                    registrableDomain.Success ? registrableDomain.Value : null);
            }
        }
    }
}
