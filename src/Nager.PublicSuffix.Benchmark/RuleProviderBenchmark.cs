using BenchmarkDotNet.Attributes;
using Nager.PublicSuffix.Models;
using Nager.PublicSuffix.RuleParsers;
using Nager.PublicSuffix.RuleProviders;

namespace Nager.PublicSuffix.Benchmark
{
    /// <summary>
    /// Measures the time and the allocations for loading the complete public suffix list
    /// </summary>
    [MemoryDiagnoser]
    public class RuleProviderBenchmark
    {
        private string _data = null!;
        private List<TldRule> _rules = null!;

        /// <summary>
        /// Reads the public suffix list
        /// </summary>
        [GlobalSetup]
        public void Setup()
        {
            this._data = File.ReadAllText(PublicSuffixListFile.Path);
            this._rules = new TldRuleParser(TldRuleDivisionFilter.All).ParseRules(this._data).ToList();
        }

        /// <summary>
        /// Reads the file, parses the rules and creates the data structure for the domain parser
        /// </summary>
        [Benchmark]
        public async Task<DomainDataStructure?> LocalFileRuleProviderBuildAsync()
        {
            var ruleProvider = new LocalFileRuleProvider(PublicSuffixListFile.Path);
            await ruleProvider.BuildAsync();

            return ruleProvider.GetDomainDataStructure();
        }

        /// <summary>
        /// Parses the rules of the list
        /// </summary>
        [Benchmark]
        public int ParseRules()
        {
            var ruleParser = new TldRuleParser(TldRuleDivisionFilter.All);

            return ruleParser.ParseRules(this._data).Count();
        }

        /// <summary>
        /// Creates the data structure for the domain parser from the parsed rules
        /// </summary>
        [Benchmark]
        public DomainDataStructure? CreateDomainDataStructure()
        {
            var ruleProvider = new StaticRuleProvider(this._rules);

            return ruleProvider.GetDomainDataStructure();
        }
    }
}
