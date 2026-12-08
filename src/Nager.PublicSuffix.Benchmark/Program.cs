using BenchmarkDotNet.Running;

// Run all benchmarks:   dotnet run -c Release --project src/Nager.PublicSuffix.Benchmark -- --filter "*"
// Run one benchmark:    dotnet run -c Release --project src/Nager.PublicSuffix.Benchmark -- --filter "*DomainParserBenchmark*"
// Without an argument the benchmark can be selected interactively
BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
