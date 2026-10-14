using RazorFmt.Core;

// RazorFmt CLI - formats Razor/Blazor source from a file or stdin.
//
// Exit codes: 0 success | 1 differences under --check | 2 usage error | 3 format failure.

const string Usage = """
RazorFmt - a deterministic Razor / Blazor formatter

Usage:
  razorfmt [options] [path]

  With no path, reads from stdin and writes to stdout.

Options:
  -w, --write            Rewrite files in place (file arguments only).
  -c, --check            Exit 1 if any file would change; write nothing.
      --indent-size <N>  Spaces per indent level (default 4).
      --tabs             Indent with tabs instead of spaces.
      --no-csharp        Do not run Roslyn over @code / @functions bodies.
      --keep-blanks      Do not collapse runs of blank lines.
  -h, --help             Show this help.
      --version          Show the version.
""";

if (HasFlag(args, "-h", "--help")) { Console.WriteLine(Usage); return 0; }
if (HasFlag(args, "--version")) { Console.WriteLine("razorfmt 0.1.0"); return 0; }

bool write = HasFlag(args, "-w", "--write");
bool check = HasFlag(args, "-c", "--check");

int indentSize = 4;
int idx = IndexOfFlag(args, "--indent-size");
if (idx >= 0)
{
    if (idx + 1 >= args.Length || !int.TryParse(args[idx + 1], out indentSize) || indentSize < 1)
    {
        Console.Error.WriteLine("razorfmt: --indent-size needs a positive integer");
        return 2;
    }
}

var options = new FormatterOptions
{
    IndentSize = indentSize,
    UseTabs = HasFlag(args, "--tabs"),
    FormatCSharp = !HasFlag(args, "--no-csharp"),
    NormalizeBlankLines = !HasFlag(args, "--keep-blanks"),
};

var paths = args.Where(a => !a.StartsWith('-')).ToList();
// Drop the value of --indent-size from the positional list.
if (idx >= 0 && idx + 1 < args.Length) paths.Remove(args[idx + 1]);

var formatter = new RazorFormatter();

if (paths.Count == 0)
{
    var input = Console.In.ReadToEnd();
    var result = formatter.Format(input, options);
    ReportDiagnostics(result);
    if (result.Success) Console.Out.Write(result.FormattedText);
    return result.Success ? 0 : 3;
}

if (paths.Count > 1 && !write && !check)
{
    Console.Error.WriteLine("razorfmt: multiple paths require --write or --check");
    return 2;
}

int exit = 0;
foreach (var path in paths)
{
    if (!File.Exists(path)) { Console.Error.WriteLine($"razorfmt: no such file: {path}"); exit = 2; continue; }

    var original = File.ReadAllText(path);
    var result = formatter.Format(original, options);
    ReportDiagnostics(result, path);

    if (!result.Success) { exit = Math.Max(exit, 3); continue; }

    bool changed = !string.Equals(original, result.FormattedText, StringComparison.Ordinal);
    if (write)
    {
        if (changed) File.WriteAllText(path, result.FormattedText);
        Console.WriteLine(changed ? $"formatted {path}" : $"unchanged {path}");
    }
    else if (check)
    {
        if (changed) { Console.WriteLine($"would reformat {path}"); exit = Math.Max(exit, 1); }
    }
    else
    {
        Console.Out.Write(result.FormattedText);
    }
}

return exit;

static bool HasFlag(string[] args, params string[] names) => args.Any(a => names.Contains(a));

static int IndexOfFlag(string[] args, params string[] names)
{
    for (int i = 0; i < args.Length; i++) if (names.Contains(args[i])) return i;
    return -1;
}

static void ReportDiagnostics(FormattingResult result, string? path = null)
{
    foreach (var d in result.Diagnostics)
    {
        var where = path is null ? (d.Line > 0 ? $"line {d.Line}" : "") : (d.Line > 0 ? $"{path}:{d.Line}" : path);
        Console.Error.WriteLine($"razorfmt: {where}: {d.Code}: {d.Message}");
    }
}
