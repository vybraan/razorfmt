using System.Diagnostics;
using RazorFmt.Core;

string path = args.Length > 0 ? args[0] : Path.Combine("RazorFmt.Core.Tests", "Fixtures");
int iterations = args.Length > 1 && int.TryParse(args[1], out int parsed) && parsed > 0 ? parsed : 5;

var files = Discover(path);
if (files.Length == 0)
{
    Console.Error.WriteLine($"razorfmt-bench: no .razor or .cshtml files under {path}");
    return 2;
}

var formatter = new RazorFormatter();
var options = new FormatterOptions();
var sources = files.Select(File.ReadAllText).ToArray();

// Warm up JIT and Roslyn caches, and fail early on a file that cannot be formatted.
foreach (var source in sources)
{
    var result = formatter.Format(source, options);
    if (!result.Success)
        return Fail(source, result);
}

// Every formatted file must be stable and may only change whitespace.
for (int i = 0; i < sources.Length; i++)
{
    var once = formatter.Format(sources[i], options);
    if (!once.Success) return Fail(sources[i], once);

    var twice = formatter.Format(once.FormattedText, options);
    if (!twice.Success) return Fail(once.FormattedText, twice);
    if (twice.FormattedText != once.FormattedText)
    {
        Console.Error.WriteLine($"razorfmt-bench: not idempotent: {files[i]}");
        return 1;
    }
    if (WithoutWhitespace(sources[i]) != WithoutWhitespace(once.FormattedText))
    {
        Console.Error.WriteLine($"razorfmt-bench: non-whitespace changed: {files[i]}");
        return 1;
    }
}
Console.WriteLine("verified: idempotent and non-whitespace preserving");

long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
var total = Stopwatch.StartNew();
for (int iteration = 0; iteration < iterations; iteration++)
{
    foreach (var source in sources)
    {
        var result = formatter.Format(source, options);
        if (!result.Success) return Fail(source, result);
    }
}
total.Stop();
long allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;

long formats = (long)iterations * sources.Length;
long bytes = sources.Sum(source => (long)source.Length);
double milliseconds = total.Elapsed.TotalMilliseconds;

Console.WriteLine("RazorFmt benchmark");
Console.WriteLine($"path:        {Path.GetFullPath(path)}");
Console.WriteLine($"files:       {sources.Length} ({bytes:N0} chars)");
Console.WriteLine($"iterations:  {iterations}");
Console.WriteLine($"formats:     {formats:N0}");
Console.WriteLine($"total:       {milliseconds:N1} ms");
Console.WriteLine($"per format:  {milliseconds / formats:N2} ms");
Console.WriteLine($"allocated:   {allocated / 1024.0 / 1024.0:N1} MB");
Console.WriteLine($"per format:  {allocated / (double)formats / 1024.0:N1} KB");

Console.WriteLine();
Console.WriteLine("slowest files (single pass):");
foreach (var (file, elapsed, fileBytes) in MeasureEach(formatter, sources, files, options))
    Console.WriteLine($"  {elapsed,8:N2} ms  {fileBytes,7:N0} chars  {Path.GetRelativePath(path, file)}");

return 0;

static (string File, double Elapsed, int Bytes)[] MeasureEach(
    RazorFormatter formatter, string[] sources, string[] files, FormatterOptions options)
{
    var timings = new List<(string File, double Elapsed, int Bytes)>(files.Length);
    for (int i = 0; i < files.Length; i++)
    {
        var watch = Stopwatch.StartNew();
        formatter.Format(sources[i], options);
        watch.Stop();
        timings.Add((files[i], watch.Elapsed.TotalMilliseconds, sources[i].Length));
    }
    return timings.OrderByDescending(t => t.Elapsed).Take(5).ToArray();
}

static int Fail(string source, FormattingResult result)
{
    Console.Error.WriteLine($"razorfmt-bench: formatting failed: {string.Join(", ", result.Diagnostics)}");
    Console.Error.WriteLine(source);
    return 1;
}

static string WithoutWhitespace(string value) =>
    new(value.Where(c => !char.IsWhiteSpace(c)).ToArray());

static string[] Discover(string path)
{
    if (File.Exists(path))
        return IsRazor(path) ? new[] { path } : Array.Empty<string>();
    if (!Directory.Exists(path))
        return Array.Empty<string>();

    var skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".git", ".vs", ".idea", "bin", "obj", "node_modules",
    };
    var pending = new Stack<string>();
    var found = new List<string>();
    pending.Push(path);
    while (pending.Count > 0)
    {
        string directory = pending.Pop();
        foreach (string file in Directory.EnumerateFiles(directory))
            if (IsRazor(file)) found.Add(file);
        foreach (string subdirectory in Directory.EnumerateDirectories(directory))
        {
            if (skip.Contains(Path.GetFileName(subdirectory))) continue;
            if (File.GetAttributes(subdirectory).HasFlag(FileAttributes.ReparsePoint)) continue;
            pending.Push(subdirectory);
        }
    }
    found.Sort(StringComparer.Ordinal);
    return found.ToArray();
}

static bool IsRazor(string path)
{
    string name = Path.GetFileName(path);
    if (!name.EndsWith(".razor", StringComparison.OrdinalIgnoreCase) &&
        !name.EndsWith(".cshtml", StringComparison.OrdinalIgnoreCase))
        return false;
    return !name.EndsWith(".g.razor", StringComparison.OrdinalIgnoreCase) &&
           !name.EndsWith(".generated.razor", StringComparison.OrdinalIgnoreCase) &&
           !name.EndsWith(".g.cshtml", StringComparison.OrdinalIgnoreCase) &&
           !name.EndsWith(".generated.cshtml", StringComparison.OrdinalIgnoreCase);
}
