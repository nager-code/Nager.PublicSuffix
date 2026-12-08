using Nager.PublicSuffix.Models;
using Nager.PublicSuffix.RuleParsers;
using Nager.PublicSuffix.RuleProviders;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Nager.PublicSuffix.UnitTest.Helpers
{
    /// <summary>
    /// Gives access to the Public Suffix List snapshot that is bundled with the test project.<para />
    /// The snapshot is read and parsed only once per test run, the tests only read from it.
    /// </summary>
    internal static class PublicSuffixListSnapshot
    {
        /// <summary>
        /// File name of the bundled Public Suffix List snapshot
        /// </summary>
        public const string FileName = "public_suffix_list.dat";

        private static readonly Lazy<IRuleProvider> _ruleProvider = new Lazy<IRuleProvider>(CreateRuleProvider);
        private static readonly Lazy<IReadOnlyList<TldRule>> _rules = new Lazy<IReadOnlyList<TldRule>>(LoadRules);

        /// <summary>
        /// Full path of the bundled Public Suffix List snapshot
        /// </summary>
        public static string FilePath => Path.Combine(AppContext.BaseDirectory, FileName);

        /// <summary>
        /// A ready to use rule provider with all rules (ICANN and private) of the snapshot
        /// </summary>
        public static IRuleProvider RuleProvider => _ruleProvider.Value;

        /// <summary>
        /// All rules (ICANN and private) of the snapshot
        /// </summary>
        public static IReadOnlyList<TldRule> Rules => _rules.Value;

        private static IRuleProvider CreateRuleProvider()
        {
            var ruleProvider = new LocalFileRuleProvider(FilePath);
            ruleProvider.BuildAsync().GetAwaiter().GetResult();

            return ruleProvider;
        }

        private static IReadOnlyList<TldRule> LoadRules()
        {
            var ruleParser = new TldRuleParser(TldRuleDivisionFilter.All);
            return ruleParser.ParseRules(File.ReadAllText(FilePath)).ToList();
        }
    }
}
