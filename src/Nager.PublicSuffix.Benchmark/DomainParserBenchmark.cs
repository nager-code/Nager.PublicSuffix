using BenchmarkDotNet.Attributes;
using Nager.PublicSuffix.DomainNormalizers;
using Nager.PublicSuffix.RuleProviders;

namespace Nager.PublicSuffix.Benchmark
{
    /// <summary>
    /// Measures the time and the allocations for a single domain with the complete public suffix list
    /// </summary>
    [MemoryDiagnoser]
    public class DomainParserBenchmark
    {
        private DomainParser _domainParser = null!;

        /// <summary>
        /// The domain normalizer of the domain parser
        /// </summary>
        [Params(DomainNormalizerType.Uri, DomainNormalizerType.IdnMapping)]
        public DomainNormalizerType Normalizer { get; set; }

        /// <summary>
        /// The domain, one for every kind of rule and input
        /// </summary>
        /// <remarks>
        /// Normal rule with one label, normal rule with two labels, wildcard rule with exception rule,
        /// unicode notation, punycode notation, top level domain that is not part of the list, invalid domain
        /// </remarks>
        [Params(
            "example.com",
            "www.amazon.co.uk",
            "www.city.kawasaki.jp",
            "www.食狮.公司.cn",
            "www.xn--85x722f.xn--55qx5d.cn",
            "sub.test.unlisted",
            "sub..example.com")]
        public string Domain { get; set; } = null!;

        /// <summary>
        /// Loads the rules and creates the domain parser
        /// </summary>
        [GlobalSetup]
        public async Task SetupAsync()
        {
            var ruleProvider = new LocalFileRuleProvider(PublicSuffixListFile.Path);
            await ruleProvider.BuildAsync();

            IDomainNormalizer domainNormalizer = this.Normalizer == DomainNormalizerType.Uri
                ? new UriDomainNormalizer()
                : new IdnMappingDomainNormalizer();

            this._domainParser = new DomainParser(ruleProvider, domainNormalizer);
        }

        /// <summary>
        /// Parse
        /// </summary>
        [Benchmark]
        public DomainInfo? Parse()
        {
            return this._domainParser.Parse(this.Domain);
        }

        /// <summary>
        /// IsValidDomain
        /// </summary>
        [Benchmark]
        public bool IsValidDomain()
        {
            return this._domainParser.IsValidDomain(this.Domain);
        }
    }
}
