using System.Diagnostics;
using RazorFmt.Core;
using Xunit.Abstractions;

namespace RazorFmt.Core.Tests;

/// <summary>
/// Guards the fixture corpus against catastrophic time or allocation regressions.
/// The limits are deliberately loose so slow or shared CI machines do not fail
/// the build; the measured values are printed for comparison between runs.
/// </summary>
public class PerformanceTests
{
    private const int Iterations = 5;
    private const double MaxSeconds = 30;
    private const long MaxAllocatedBytes = 500L * 1024 * 1024;

    private readonly RazorFormatter _formatter = new();
    private readonly ITestOutputHelper _output;

    public PerformanceTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void FixtureCorpusStaysWithinBudget()
    {
        string fixtureDir = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        string[] files = Directory.GetFiles(fixtureDir, "*.razor")
            .Concat(Directory.GetFiles(fixtureDir, "*.cshtml"))
            .Order()
            .ToArray();
        Assert.NotEmpty(files);

        var sources = files.Select(File.ReadAllText).ToArray();
        var options = new FormatterOptions();

        foreach (var source in sources)
        {
            var warmup = _formatter.Format(source, options);
            Assert.True(warmup.Success, string.Join(", ", warmup.Diagnostics));
        }

        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        var stopwatch = Stopwatch.StartNew();
        for (int iteration = 0; iteration < Iterations; iteration++)
        {
            foreach (var source in sources)
            {
                var result = _formatter.Format(source, options);
                Assert.True(result.Success, string.Join(", ", result.Diagnostics));
            }
        }
        stopwatch.Stop();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;

        long formats = (long)Iterations * sources.Length;
        _output.WriteLine($"files: {sources.Length}");
        _output.WriteLine($"formats: {formats}");
        _output.WriteLine($"total: {stopwatch.Elapsed.TotalMilliseconds:N1} ms");
        _output.WriteLine($"per format: {stopwatch.Elapsed.TotalMilliseconds / formats:N2} ms");
        _output.WriteLine($"allocated: {allocated / 1024.0 / 1024.0:N1} MB");
        _output.WriteLine($"per format: {allocated / (double)formats / 1024.0:N1} KB");

        Assert.True(stopwatch.Elapsed.TotalSeconds < MaxSeconds,
            $"fixture corpus took {stopwatch.Elapsed.TotalSeconds:N1}s");
        Assert.True(allocated < MaxAllocatedBytes,
            $"fixture corpus allocated {allocated / 1024.0 / 1024.0:N1} MB");
    }
}
