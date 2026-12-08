using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nager.PublicSuffix.Unicode;
using Nager.PublicSuffix.UnitTest.Helpers;
using System;
using System.Collections.Generic;

namespace Nager.PublicSuffix.UnitTest.Unicode
{
    /// <summary>
    /// The library has its own implementation of the Unicode Normalization Form C,
    /// it is checked with the conformance test of the Unicode Consortium (NormalizationTest.txt)
    /// </summary>
    [TestClass]
    public class NormalizationFormCTest
    {
        private const string TestFileName = "NormalizationTest.txt";

        private static void AssertNoFailures(List<string> failures, int testCount)
        {
            Assert.IsGreaterThan(15000, testCount);
            Assert.IsEmpty(failures, $"{failures.Count} failures, the first are:{Environment.NewLine}{string.Join(Environment.NewLine, failures.GetRange(0, Math.Min(20, failures.Count)))}");
        }

        /// <summary>
        /// The invariants of the test suite: c2 == toNFC(c1) == toNFC(c2) == toNFC(c3) and c4 == toNFC(c4) == toNFC(c5)
        /// </summary>
        [TestMethod]
        public void Normalize_ConformanceTest_GivesExpectedResult()
        {
            var failures = new List<string>();
            var testCount = 0;

            foreach (var (lineNumber, columns) in UnicodeTestData.ReadLines(TestFileName))
            {
                if (columns[0].StartsWith('@'))
                {
                    continue;
                }

                testCount++;

                var c1 = UnicodeTestData.CodePointsToString(columns[0]);
                var c2 = UnicodeTestData.CodePointsToString(columns[1]);
                var c3 = UnicodeTestData.CodePointsToString(columns[2]);
                var c4 = UnicodeTestData.CodePointsToString(columns[3]);
                var c5 = UnicodeTestData.CodePointsToString(columns[4]);

                foreach (var (source, expected) in new[] { (c1, c2), (c2, c2), (c3, c2), (c4, c4), (c5, c4) })
                {
                    var normalized = NormalizationFormC.Normalize(source);
                    if (normalized != expected)
                    {
                        failures.Add($"line {lineNumber}: {UnicodeTestData.Describe(source)} gives {UnicodeTestData.Describe(normalized)}, expected {UnicodeTestData.Describe(expected)}");
                    }

                    if (NormalizationFormC.IsNormalized(source) != (source == expected))
                    {
                        failures.Add($"line {lineNumber}: IsNormalized({UnicodeTestData.Describe(source)}) is {NormalizationFormC.IsNormalized(source)}");
                    }
                }

                //A text in front of and behind the characters must not change the result
                var embedded = NormalizationFormC.Normalize($"a{c1}b.c");
                if (embedded != $"a{c2}b.c" && !StartsWithCombiningCharacter(c2))
                {
                    failures.Add($"line {lineNumber}: embedded {UnicodeTestData.Describe(c1)} gives {UnicodeTestData.Describe(embedded)}");
                }
            }

            AssertNoFailures(failures, testCount);
        }

        /// <summary>
        /// A code point that part 1 of the test suite does not list is not changed by a normalization
        /// </summary>
        [TestMethod]
        public void Normalize_CodePointNotInConformanceTest_IsUnchanged()
        {
            var listedCodePoints = new HashSet<string>();
            var isPart1 = false;

            foreach (var (_, columns) in UnicodeTestData.ReadLines(TestFileName))
            {
                if (columns[0].StartsWith('@'))
                {
                    isPart1 = columns[0].StartsWith("@Part1", StringComparison.Ordinal);
                    continue;
                }

                if (isPart1)
                {
                    listedCodePoints.Add(UnicodeTestData.CodePointsToString(columns[0]));
                }
            }

            var failures = new List<string>();
            var testCount = 0;

            for (var codePoint = 0; codePoint <= 0x10FFFF; codePoint++)
            {
                if (codePoint >= 0xD800 && codePoint <= 0xDFFF)
                {
                    continue;
                }

                var text = char.ConvertFromUtf32(codePoint);
                if (listedCodePoints.Contains(text))
                {
                    continue;
                }

                testCount++;

                if (!ReferenceEquals(NormalizationFormC.Normalize(text), text) || !NormalizationFormC.IsNormalized(text))
                {
                    failures.Add($"U+{codePoint:X4} is changed");
                }
            }

            AssertNoFailures(failures, testCount);
        }

        [TestMethod]
        [DataRow("", "")]
        [DataRow("example.com", "example.com")]
        [DataRow("mu\u0308nchen.de", "m\u00fcnchen.de")]
        [DataRow("m\u00fcnchen.de", "m\u00fcnchen.de")]
        //Hangul syllables are composed by calculation
        [DataRow("\u1112\u1161\u11ab\u1100\u1173\u11af", "\ud55c\uae00")]
        [DataRow("\ud558\u11ab", "\ud55c")]
        //The order of the marks is corrected, the dot below (220) comes in front of the dot above (230)
        [DataRow("d\u0307\u0323", "\u1e0d\u0307")]
        //A surrogate without its partner stays unchanged
        [DataRow("a\ud800", "a\ud800")]
        [DataRow("\udc00e\u0301", "\udc00\u00e9")]
        public void Normalize_Text_GivesNormalizationFormC(string text, string expected)
        {
            Assert.AreEqual(expected, NormalizationFormC.Normalize(text));
            Assert.AreEqual(text == expected, NormalizationFormC.IsNormalized(text));
        }

        [TestMethod]
        public void Normalize_LongText_GivesNormalizationFormC()
        {
            //Longer than the buffer on the stack
            var text = string.Concat(System.Linq.Enumerable.Repeat("e\u0301", 1000));
            var expected = new string('\u00e9', 1000);

            Assert.AreEqual(expected, NormalizationFormC.Normalize(text));
        }

        private static bool StartsWithCombiningCharacter(string text)
        {
            //The character in front of the text composes with it or reorders it, the expected value of the test suite does not apply
            return text.Length > 0 && (NormalizationFormC.GetCombiningClass(char.ConvertToUtf32(text, 0)) != 0 || !NormalizationFormC.IsNormalized($"a{text}"));
        }
    }
}
