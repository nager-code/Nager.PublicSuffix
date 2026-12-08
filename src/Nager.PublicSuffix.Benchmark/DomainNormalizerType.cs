namespace Nager.PublicSuffix.Benchmark
{
    /// <summary>
    /// The domain normalizer of the domain parser
    /// </summary>
    public enum DomainNormalizerType
    {
        /// <summary>
        /// UriDomainNormalizer, the default of the domain parser
        /// </summary>
        Uri,

        /// <summary>
        /// IdnMappingDomainNormalizer
        /// </summary>
        IdnMapping
    }
}
