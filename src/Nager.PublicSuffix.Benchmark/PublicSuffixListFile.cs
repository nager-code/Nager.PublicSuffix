namespace Nager.PublicSuffix.Benchmark
{
    /// <summary>
    /// The snapshot of the public suffix list that is used by the benchmarks
    /// </summary>
    internal static class PublicSuffixListFile
    {
        /// <summary>
        /// The path of the file, it is part of the output directory
        /// </summary>
        public static string Path => System.IO.Path.Combine(AppContext.BaseDirectory, "public_suffix_list.dat");
    }
}
