using BenchmarkDotNet.Running;
using BitCheck.Benchmarks;

var summaries = BenchmarkSwitcher.FromAssembly(typeof(HashBenchmarks).Assembly).Run(args).ToArray();
var informationOnly = args.Any(arg => arg is "--help" or "--version" or "--info" or "--list");

if ((!informationOnly && summaries.Length == 0) ||
    summaries.Any(summary => summary.HasCriticalValidationErrors ||
        summary.Reports.Length == 0 || summary.Reports.Any(report => !report.Success)))
{
    return 1;
}

return 0;
