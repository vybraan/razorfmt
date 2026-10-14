using RazorFmt.Cli;
using RazorFmt.Core;

// Exit codes: 0 success | 1 differences under --check | 2 usage error | 3 failure.
const string Usage = """
RazorFmt - a standalone Razor / Blazor formatter

Usage: razorfmt [options] [file-or-directory ...]
  With no path, reads from stdin and writes to stdout.
  Directories are scanned recursively for .razor files (requires --write or --check).

Options:
  -w, --write            Rewrite changed files in place.
  -c, --check            Exit 1 if a file would change; write nothing.
      --indent-size <N>  Override .editorconfig indent_size (default 4).
      --tabs             Override .editorconfig indent_style with tabs.
      --no-csharp        Do not run Roslyn over @code / @functions bodies.
      --keep-blanks      Do not collapse runs of blank lines.
  -h, --help             Show this help.
      --version          Show the version.
""";

bool write = false, check = false, tabs = false, csharp = true, blanks = true;
int? indentSize = null;
var paths = new List<string>();
for (int i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "-h": case "--help": Console.WriteLine(Usage); return 0;
        case "--version": Console.WriteLine("razorfmt 0.1.0"); return 0;
        case "-w": case "--write": write = true; break;
        case "-c": case "--check": check = true; break;
        case "--tabs": tabs = true; break;
        case "--no-csharp": csharp = false; break;
        case "--keep-blanks": blanks = false; break;
        case "--indent-size":
            if (++i >= args.Length || !int.TryParse(args[i], out int size) || size < 1)
            {
                Console.Error.WriteLine("razorfmt: --indent-size needs a positive integer");
                return 2;
            }
            indentSize = size;
            break;
        default:
            if (args[i].StartsWith('-'))
            {
                Console.Error.WriteLine($"razorfmt: unknown option: {args[i]}");
                return 2;
            }
            paths.Add(args[i]);
            break;
    }
}

if (write && check)
{
    Console.Error.WriteLine("razorfmt: --write and --check cannot be combined");
    return 2;
}
if (write && paths.Count == 0)
{
    Console.Error.WriteLine("razorfmt: --write needs a file or directory");
    return 2;
}
if (paths.Count > 1 && !write && !check || paths.Any(Directory.Exists) && !write && !check)
{
    Console.Error.WriteLine("razorfmt: multiple paths and directories require --write or --check");
    return 2;
}

var formatter = new RazorFormatter();
FormatterOptions Options(FormatterOptions basis) => basis with
{
    IndentSize = indentSize ?? basis.IndentSize,
    UseTabs = tabs || basis.UseTabs,
    FormatCSharp = csharp,
    NormalizeBlankLines = blanks,
};

if (paths.Count == 0)
{
    var input = Console.In.ReadToEnd();
    var result = formatter.Format(input, Options(new FormatterOptions()));
    ReportDiagnostics(result);
    if (!result.Success) return 3;
    if (check) return result.FormattedText == input ? 0 : 1;
    Console.Out.Write(result.FormattedText);
    return 0;
}

int exit = 0;
var seen = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
foreach (var path in paths)
{
    try
    {
        foreach (var file in ProjectFiles.Discover(path))
        {
            if (!seen.Add(Path.GetFullPath(file))) continue;
            if (!Path.GetExtension(file).Equals(".razor", StringComparison.OrdinalIgnoreCase))
            {
                Console.Error.WriteLine($"razorfmt: only .razor files are supported: {file}");
                exit = Math.Max(exit, 2);
                continue;
            }
            var original = File.ReadAllText(file);
            var result = formatter.Format(original, Options(EditorConfig.ForFile(file)));
            ReportDiagnostics(result, file);
            if (!result.Success) { exit = 3; continue; }

            bool changed = !string.Equals(original, result.FormattedText, StringComparison.Ordinal);
            if (write)
            {
                if (changed) File.WriteAllText(file, result.FormattedText);
                Console.WriteLine(changed ? $"formatted {file}" : $"unchanged {file}");
            }
            else if (check)
            {
                if (changed) { Console.WriteLine($"would reformat {file}"); exit = Math.Max(exit, 1); }
            }
            else Console.Out.Write(result.FormattedText);
        }
    }
    catch (FileNotFoundException)
    {
        Console.Error.WriteLine($"razorfmt: no such file or directory: {path}");
        exit = Math.Max(exit, 2);
    }
    catch (IOException ex)
    {
        Console.Error.WriteLine($"razorfmt: {path}: {ex.Message}");
        exit = 3;
    }
    catch (UnauthorizedAccessException ex)
    {
        Console.Error.WriteLine($"razorfmt: {path}: {ex.Message}");
        exit = 3;
    }
}
return exit;

static void ReportDiagnostics(FormattingResult result, string? path = null)
{
    foreach (var d in result.Diagnostics)
    {
        var where = path is null ? (d.Line > 0 ? $"line {d.Line}" : "stdin") :
            d.Line > 0 ? $"{path}:{d.Line}" : path;
        Console.Error.WriteLine($"razorfmt: {where}: {d.Code}: {d.Message}");
    }
}
