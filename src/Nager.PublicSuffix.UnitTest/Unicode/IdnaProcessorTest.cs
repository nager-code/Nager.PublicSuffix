using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nager.PublicSuffix.Unicode;
using Nager.PublicSuffix.UnitTest.Helpers;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Nager.PublicSuffix.UnitTest.Unicode
{
    /// <summary>
    /// The library has its own implementation of the Unicode IDNA Compatibility Processing (UTS #46),
    /// it is checked with the conformance test of the Unicode Consortium (IdnaTestV2.txt)
    /// </summary>
    [TestClass]
    public class IdnaProcessorTest
    {
        private const string TestFileName = "IdnaTestV2.txt";

        //The library does not check the position of a hyphen (CheckHyphens) and leaves the check of the ASCII characters
        //to the domain normalizer (UseSTD3ASCIIRules), the test file lists the errors of these checks separately.
        //X4_2 marks an empty label, the DomainParser rejects it.
        private static readonly string[] IgnoredStatusCodes = ["V2", "V3", "U1", "X4_2"];

        private static string ToUnicode(string source)
        {
            if (!IdnaProcessor.TryProcess(source, out _, out var labels))
            {
                return null;
            }

            return string.Join(".", Enumerable.Reverse(labels));
        }

        private static string[] ParseStatusCodes(string status)
        {
            return status
                .Trim('[', ']')
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }

        [TestMethod]
        public void TryProcess_ConformanceTest_GivesExpectedResult()
        {
            var failures = new List<string>();
            var testCount = 0;
            var validCount = 0;

            foreach (var (lineNumber, columns) in UnicodeTestData.ReadLines(TestFileName))
            {
                testCount++;

                var source = columns[0] == "\"\"" ? string.Empty : UnicodeTestData.Unescape(columns[0]);
                var expected = columns[1].Length == 0 ? source : columns[1] == "\"\"" ? string.Empty : UnicodeTestData.Unescape(columns[1]);
                var statusCodes = ParseStatusCodes(columns[2]);
                var expectsError = statusCodes.Except(IgnoredStatusCodes).Any();

                var result = ToUnicode(source);

                if (expectsError)
                {
                    if (result != null)
                    {
                        failures.Add($"line {lineNumber}: {UnicodeTestData.Describe(source)} gives {UnicodeTestData.Describe(result)}, expected an error {columns[2]}");
                    }

                    continue;
                }

                validCount++;

                if (result != expected)
                {
                    failures.Add($"line {lineNumber}: {UnicodeTestData.Describe(source)} gives {UnicodeTestData.Describe(result)}, expected {UnicodeTestData.Describe(expected)} {columns[2]}");
                }
            }

            Assert.IsEmpty(failures, $"{failures.Count} failures of {testCount} tests, the first are:{Environment.NewLine}{string.Join(Environment.NewLine, failures.GetRange(0, Math.Min(40, failures.Count)))}");
            Assert.IsGreaterThan(6000, testCount);
            Assert.IsGreaterThan(500, validCount);
        }

        [TestMethod]
        public void TryProcess_ProcessedDomain_IsNotChangedAgain()
        {
            //The result is the canonical form of a domain, a second processing gives the same text
            var failures = new List<string>();
            var validCount = 0;

            var sources = UnicodeTestData.ReadLines(TestFileName)
                .Select(x => UnicodeTestData.Unescape(x.columns[0]))
                .Concat(UnicodeTestData.ReadLines("NormalizationTest.txt")
                    .Where(x => !x.columns[0].StartsWith('@'))
                    .Select(x => $"a{UnicodeTestData.CodePointsToString(x.columns[0])}b.com"));

            foreach (var source in sources)
            {
                if (!IdnaProcessor.TryProcess(source, out var mappedDomain, out var labels))
                {
                    continue;
                }

                validCount++;

                if (!IdnaProcessor.TryProcess(mappedDomain, out var mappedAgain, out var labelsAgain) ||
                    mappedAgain != mappedDomain ||
                    !labels.SequenceEqual(labelsAgain))
                {
                    failures.Add($"{UnicodeTestData.Describe(source)} gives {UnicodeTestData.Describe(mappedDomain)}, this gives {UnicodeTestData.Describe(mappedAgain)}");
                    continue;
                }

                //The labels are the domain in Unicode, they are canonical too
                var unicodeDomain = string.Join(".", Enumerable.Reverse(labels));
                if (!IdnaProcessor.TryProcess(unicodeDomain, out var mappedUnicodeDomain, out _) || mappedUnicodeDomain != unicodeDomain)
                {
                    failures.Add($"{UnicodeTestData.Describe(source)} gives the labels {UnicodeTestData.Describe(unicodeDomain)}, they give {UnicodeTestData.Describe(mappedUnicodeDomain)}");
                }
            }

            Assert.IsEmpty(failures, $"{failures.Count} failures, the first are:{Environment.NewLine}{string.Join(Environment.NewLine, failures.GetRange(0, Math.Min(40, failures.Count)))}");
            Assert.IsGreaterThan(10000, validCount);
        }
    }
}
