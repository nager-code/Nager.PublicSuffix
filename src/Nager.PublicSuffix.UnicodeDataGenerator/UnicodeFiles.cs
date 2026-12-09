using System.Globalization;

namespace Nager.PublicSuffix.UnicodeDataGenerator
{
    /// <summary>
    /// The properties of all code points that the library needs
    /// </summary>
    internal sealed class UnicodeFiles
    {
        public const int CodePointCount = 0x110000;

        /// <summary>The status of UTS #46: valid, deviation, mapped, ignored or disallowed</summary>
        public string[] IdnaStatus { get; } = new string[CodePointCount];

        /// <summary>The mapping of UTS #46 for a code point with the status mapped</summary>
        public string?[] IdnaMapping { get; } = new string?[CodePointCount];

        public string[] BidiClass { get; } = new string[CodePointCount];

        public string[] JoiningType { get; } = new string[CodePointCount];

        public string[] GeneralCategory { get; } = new string[CodePointCount];

        public int[] CombiningClass { get; } = new int[CodePointCount];

        /// <summary>NFC_Quick_Check: Y, M or N</summary>
        public char[] NfcQuickCheck { get; } = new char[CodePointCount];

        public bool[] CompositionExclusion { get; } = new bool[CodePointCount];

        /// <summary>The canonical decomposition mapping of UnicodeData.txt, not recursively applied</summary>
        public Dictionary<int, int[]> CanonicalDecomposition { get; } = new Dictionary<int, int[]>();

        public static UnicodeFiles Read(string directory)
        {
            var data = new UnicodeFiles();

            Array.Fill(data.BidiClass, "L");
            Array.Fill(data.JoiningType, "U");
            Array.Fill(data.GeneralCategory, "Cn");
            Array.Fill(data.NfcQuickCheck, 'Y');

            foreach (var (start, end, fields) in ReadRanges(Path.Combine(directory, "IdnaMappingTable.txt")))
            {
                var status = fields[0];
                if (status is not ("valid" or "deviation" or "mapped" or "ignored" or "disallowed"))
                {
                    throw new InvalidDataException($"Unknown status {status} in IdnaMappingTable.txt, the generator and the library must be extended");
                }

                for (var codePoint = start; codePoint <= end; codePoint++)
                {
                    data.IdnaStatus[codePoint] = status;
                    data.IdnaMapping[codePoint] = status == "mapped" ? ToString(fields[1]) : null;
                }
            }

            for (var codePoint = 0; codePoint < CodePointCount; codePoint++)
            {
                if (data.IdnaStatus[codePoint] == null)
                {
                    throw new InvalidDataException($"IdnaMappingTable.txt has no status for U+{codePoint:X4}");
                }
            }

            foreach (var (start, end, fields) in ReadRanges(Path.Combine(directory, "DerivedBidiClass.txt")))
            {
                Array.Fill(data.BidiClass, fields[0], start, end - start + 1);
            }

            foreach (var (start, end, fields) in ReadRanges(Path.Combine(directory, "DerivedJoiningType.txt")))
            {
                Array.Fill(data.JoiningType, fields[0], start, end - start + 1);
            }

            foreach (var (start, end, fields) in ReadRanges(Path.Combine(directory, "DerivedNormalizationProps.txt")))
            {
                if (fields[0] == "NFC_QC")
                {
                    Array.Fill(data.NfcQuickCheck, fields[1][0], start, end - start + 1);
                }
                else if (fields[0] == "Full_Composition_Exclusion")
                {
                    Array.Fill(data.CompositionExclusion, true, start, end - start + 1);
                }
            }

            ReadUnicodeData(Path.Combine(directory, "UnicodeData.txt"), data);

            return data;
        }

        private static void ReadUnicodeData(string filePath, UnicodeFiles data)
        {
            var rangeStart = -1;

            foreach (var line in File.ReadLines(filePath))
            {
                var fields = line.Split(';');
                var codePoint = int.Parse(fields[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture);

                // A range of code points with the same properties consists of two lines: <CJK Ideograph, First> and <CJK Ideograph, Last>
                if (fields[1].EndsWith(", First>", StringComparison.Ordinal))
                {
                    rangeStart = codePoint;
                    continue;
                }

                var start = fields[1].EndsWith(", Last>", StringComparison.Ordinal) ? rangeStart : codePoint;
                for (var i = start; i <= codePoint; i++)
                {
                    data.GeneralCategory[i] = fields[2];
                    data.CombiningClass[i] = int.Parse(fields[3], CultureInfo.InvariantCulture);
                }

                // A compatibility decomposition starts with a tag like <compat>, NFC only uses the canonical decompositions
                if (fields[5].Length > 0 && fields[5][0] != '<')
                {
                    data.CanonicalDecomposition[codePoint] = fields[5]
                        .Split(' ')
                        .Select(x => int.Parse(x, NumberStyles.HexNumber, CultureInfo.InvariantCulture))
                        .ToArray();
                }
            }
        }

        /// <summary>
        /// Reads a file with lines like <c>0041..005A ; value ; value # comment</c>
        /// </summary>
        private static IEnumerable<(int start, int end, string[] fields)> ReadRanges(string filePath)
        {
            foreach (var line in File.ReadLines(filePath))
            {
                var commentIndex = line.IndexOf('#');
                var content = (commentIndex < 0 ? line : line[..commentIndex]).Trim();
                if (content.Length == 0)
                {
                    continue;
                }

                var fields = content.Split(';').Select(x => x.Trim()).ToArray();
                var range = fields[0].Split("..");
                var start = int.Parse(range[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                var end = int.Parse(range[^1], NumberStyles.HexNumber, CultureInfo.InvariantCulture);

                yield return (start, end, fields[1..]);
            }
        }

        private static string ToString(string codePoints)
        {
            return string.Concat(codePoints
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(x => char.ConvertFromUtf32(int.Parse(x, NumberStyles.HexNumber, CultureInfo.InvariantCulture))));
        }
    }
}
