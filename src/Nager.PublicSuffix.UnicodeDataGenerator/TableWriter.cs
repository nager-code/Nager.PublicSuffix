using System.Globalization;
using System.Text;

namespace Nager.PublicSuffix.UnicodeDataGenerator
{
    /// <summary>
    /// Writes the tables as C# source code
    /// </summary>
    /// <remarks>
    /// The bit layout of the values must match the classes <c>IdnaTable</c> and <c>NormalizationTable</c> of the library.
    /// </remarks>
    internal static class TableWriter
    {
        private const int ValuesPerLine = 12;

        private static readonly string[] IdnaStatuses = ["valid", "deviation", "mapped", "ignored", "disallowed"];
        private static readonly string[] BidiClasses = ["", "L", "R", "AL", "AN", "EN", "ES", "CS", "ET", "ON", "BN", "NSM"];
        private static readonly string[] JoiningTypes = ["", "L", "R", "D", "T"];

        public static string CreateIdnaData(UnicodeFiles data, string version)
        {
            // Every different mapping is stored once
            var mappings = new List<string> { string.Empty };
            var mappingIndexes = new Dictionary<string, int>();

            var rangeStarts = new List<int>();
            var rangeValues = new List<int>();

            for (var codePoint = 0; codePoint < UnicodeFiles.CodePointCount; codePoint++)
            {
                var status = Array.IndexOf(IdnaStatuses, data.IdnaStatus[codePoint]);
                int value;

                if (data.IdnaStatus[codePoint] == "mapped")
                {
                    var mapping = data.IdnaMapping[codePoint]!;
                    if (!mappingIndexes.TryGetValue(mapping, out var mappingIndex))
                    {
                        mappingIndex = mappings.Count;
                        mappings.Add(mapping);
                        mappingIndexes.Add(mapping, mappingIndex);
                    }

                    // Bits 3-15: index of the mapping
                    value = status | (mappingIndex << 3);
                }
                else if (data.IdnaStatus[codePoint] is "valid" or "deviation")
                {
                    // Bits 3-6: bidi class, bits 7-9: joining type, bit 10: combining mark
                    var bidiClass = Math.Max(0, Array.IndexOf(BidiClasses, data.BidiClass[codePoint]));
                    var joiningType = Math.Max(0, Array.IndexOf(JoiningTypes, data.JoiningType[codePoint]));
                    var mark = data.GeneralCategory[codePoint][0] == 'M' ? 1 : 0;

                    value = status | (bidiClass << 3) | (joiningType << 7) | (mark << 10);
                }
                else
                {
                    value = status;
                }

                if (value > ushort.MaxValue)
                {
                    throw new InvalidDataException("The value of a range does not fit into 16 bits, the layout of the table must be changed");
                }

                if (rangeValues.Count == 0 || rangeValues[^1] != value)
                {
                    rangeStarts.Add(codePoint);
                    rangeValues.Add(value);
                }
            }

            // Offsets of the mappings in one string, the length of a mapping is the difference to the next offset
            var mappingOffsets = new List<int>();
            var mappingPool = new StringBuilder();
            foreach (var mapping in mappings)
            {
                mappingOffsets.Add(mappingPool.Length);
                mappingPool.Append(mapping);
            }

            mappingOffsets.Add(mappingPool.Length);
            if (mappingPool.Length > ushort.MaxValue)
            {
                throw new InvalidDataException("The mappings do not fit into 16 bit offsets, the layout of the table must be changed");
            }

            var source = CreateHeader(version, "IdnaData", "The mapping table of UTS #46 (IdnaMappingTable.txt) with the bidi class, the joining type and the mark property of the valid code points");
            source.AppendLine($"        /// <summary>The version of the Unicode Standard of the tables</summary>");
            source.AppendLine($"        public const string UnicodeVersion = \"{version}\";");
            source.AppendLine();
            AppendArray(source, "int", "RangeStarts", "The first code point of every range, a range ends before the start of the next range", rangeStarts, 5);
            AppendArray(source, "ushort", "RangeValues", "Bits 0-2: status. Status mapped: bits 3-15 index of the mapping. Status valid or deviation: bits 3-6 bidi class, bits 7-9 joining type, bit 10 combining mark", rangeValues, 4);
            AppendArray(source, "ushort", "MappingOffsets", "The offset of every mapping in <see cref=\"MappingPool\"/>, a mapping ends at the offset of the next mapping", mappingOffsets, 4);
            AppendString(source, "MappingPool", "All mappings one after another", mappingPool.ToString());

            return CreateFooter(source);
        }

        public static string CreateNormalizationData(UnicodeFiles data, string version)
        {
            var rangeStarts = new List<int>();
            var rangeValues = new List<int>();

            for (var codePoint = 0; codePoint < UnicodeFiles.CodePointCount; codePoint++)
            {
                var quickCheck = data.NfcQuickCheck[codePoint] switch
                {
                    'Y' => 0,
                    'M' => 1,
                    'N' => 2,
                    _ => throw new InvalidDataException($"Unknown value {data.NfcQuickCheck[codePoint]} of NFC_Quick_Check")
                };

                // Bits 0-7: canonical combining class, bits 8-9: NFC_Quick_Check
                var value = data.CombiningClass[codePoint] | (quickCheck << 8);

                if (rangeValues.Count == 0 || rangeValues[^1] != value)
                {
                    rangeStarts.Add(codePoint);
                    rangeValues.Add(value);
                }
            }

            // The full canonical decomposition of every code point that has one, the Hangul syllables are decomposed by calculation
            var decompositionCodePoints = new List<int>();
            var decompositionOffsets = new List<int>();
            var decompositionPool = new StringBuilder();

            foreach (var codePoint in data.CanonicalDecomposition.Keys.Order())
            {
                decompositionCodePoints.Add(codePoint);
                decompositionOffsets.Add(decompositionPool.Length);
                AppendFullDecomposition(data, codePoint, decompositionPool);
            }

            decompositionOffsets.Add(decompositionPool.Length);
            if (decompositionPool.Length > ushort.MaxValue)
            {
                throw new InvalidDataException("The decompositions do not fit into 16 bit offsets, the layout of the table must be changed");
            }

            // The primary composites: a pair of code points is composed if its composite is not excluded from the composition
            var compositions = new SortedDictionary<ulong, int>();
            foreach (var decomposition in data.CanonicalDecomposition)
            {
                if (decomposition.Value.Length != 2 || data.CompositionExclusion[decomposition.Key])
                {
                    continue;
                }

                compositions.Add(((ulong)decomposition.Value[0] << 32) | (uint)decomposition.Value[1], decomposition.Key);
            }

            var source = CreateHeader(version, "NormalizationData", "The data of the Unicode Normalization Form C (UnicodeData.txt and DerivedNormalizationProps.txt)");
            AppendArray(source, "int", "RangeStarts", "The first code point of every range, a range ends before the start of the next range", rangeStarts, 5);
            AppendArray(source, "ushort", "RangeValues", "Bits 0-7: canonical combining class, bits 8-9: NFC_Quick_Check (0 yes, 1 maybe, 2 no)", rangeValues, 4);
            AppendArray(source, "int", "DecompositionCodePoints", "The code points with a canonical decomposition in ascending order", decompositionCodePoints, 5);
            AppendArray(source, "ushort", "DecompositionOffsets", "The offset of every decomposition in <see cref=\"DecompositionPool\"/>, a decomposition ends at the offset of the next decomposition", decompositionOffsets, 4);
            AppendString(source, "DecompositionPool", "All full canonical decompositions one after another", decompositionPool.ToString());
            AppendArray(source, "ulong", "CompositionPairs", "The pairs of code points that are composed in ascending order, the first code point in the upper 32 bits", compositions.Keys.ToList(), 10);
            AppendArray(source, "int", "CompositionResults", "The composite of every pair of <see cref=\"CompositionPairs\"/>", compositions.Values.ToList(), 5);

            return CreateFooter(source);
        }

        private static void AppendFullDecomposition(UnicodeFiles data, int codePoint, StringBuilder target)
        {
            if (!data.CanonicalDecomposition.TryGetValue(codePoint, out var decomposition))
            {
                target.Append(char.ConvertFromUtf32(codePoint));
                return;
            }

            foreach (var part in decomposition)
            {
                AppendFullDecomposition(data, part, target);
            }
        }

        private static StringBuilder CreateHeader(string version, string className, string summary)
        {
            var source = new StringBuilder();
            source.AppendLine("// <auto-generated>");
            source.AppendLine("// This file is created by the project Nager.PublicSuffix.UnicodeDataGenerator, do not change it by hand.");
            source.AppendLine($"// Source: Unicode Character Database and UTS #46, version {version}, https://www.unicode.org/Public/{version}/");
            source.AppendLine("// Copyright © Unicode, Inc. Unicode and the Unicode Logo are registered trademarks of Unicode, Inc. in the U.S. and other countries.");
            source.AppendLine("// For terms of use and license, see https://www.unicode.org/terms_of_use.html");
            source.AppendLine("// </auto-generated>");
            source.AppendLine();
            source.AppendLine("namespace Nager.PublicSuffix.Unicode");
            source.AppendLine("{");
            source.AppendLine("    /// <summary>");
            source.AppendLine($"    /// {summary}");
            source.AppendLine("    /// </summary>");
            source.AppendLine($"    internal static class {className}");
            source.AppendLine("    {");

            return source;
        }

        private static string CreateFooter(StringBuilder source)
        {
            // Remove the empty line after the last member
            source.Length -= Environment.NewLine.Length;
            source.AppendLine("    }");
            source.AppendLine("}");

            return source.ToString();
        }

        private static void AppendArray<T>(StringBuilder source, string type, string name, string summary, IReadOnlyList<T> values, int hexDigits) where T : IFormattable
        {
            source.AppendLine($"        /// <summary>{summary}</summary>");
            source.AppendLine($"        public static readonly {type}[] {name} =");
            source.AppendLine("        [");

            for (var i = 0; i < values.Count; i += ValuesPerLine)
            {
                source.Append("            ");
                source.AppendJoin(", ", values.Skip(i).Take(ValuesPerLine).Select(x => $"0x{x.ToString($"X{hexDigits}", CultureInfo.InvariantCulture)}"));
                source.AppendLine(",");
            }

            source.AppendLine("        ];");
            source.AppendLine();
        }

        private static void AppendString(StringBuilder source, string name, string summary, string value)
        {
            const int charactersPerLine = 20;

            source.AppendLine($"        /// <summary>{summary}</summary>");
            source.AppendLine($"        public const string {name} =");

            for (var i = 0; i < value.Length; i += charactersPerLine)
            {
                var part = value.Substring(i, Math.Min(charactersPerLine, value.Length - i));
                var isLastPart = i + charactersPerLine >= value.Length;

                source.Append("            \"");
                foreach (var character in part)
                {
                    source.Append(CultureInfo.InvariantCulture, $"\\u{(int)character:X4}");
                }

                source.AppendLine(isLastPart ? "\";" : "\" +");
            }

            source.AppendLine();
        }
    }
}
