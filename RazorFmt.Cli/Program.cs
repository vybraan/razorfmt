using System.Text;
using RazorFmt.Cli;
using RazorFmt.Core;

// Exit codes: 0 success | 1 differences under --check | 2 usage error | 3 failure.
const string Usage = """
RazorFmt - a standalone Razor / Blazor formatter

Usage: razorfmt [options] [file-or-directory ...]
  With no path, reads from stdin and writes to stdout.
  Directories are scanned recursively for .razor and .cshtml files (requires --write or --check).

Options:
  -w, --write            Rewrite changed files in place.
  -c, --check            Exit 1 if a file would change; write nothing.
  -d, --diff             Print a unified diff; write nothing.
      --indent-size <N>  Override .editorconfig indent_size (default 4).
      --tabs             Override .editorconfig indent_style with tabs.
      --no-csharp        Do not run Roslyn over @code / @functions bodies.
      --keep-blanks      Do not collapse runs of blank lines.
      --split-tags       Put adjacent tags on separate lines (may add inline whitespace).
      --no-split-tags    Disable split_tags from .editorconfig.
      --wrap-attributes  Put each attribute of a long tag on its own line.
      --no-wrap-attributes  Disable wrap_attributes from .editorconfig.
      --max-line-length <N>  Wrap tags longer than N columns (default 120).
      --split-code       Reflow one-line C# statements and methods.
      --no-split-code    Disable split_code from .editorconfig.
  -h, --help             Show this help.
      --version          Show the version.
""";

bool write = false, check = false, diff = false, tabs = false, csharp = true, blanks = true;
bool? splitTags = null, wrapAttributes = null, splitCode = null;
int? indentSize = null;
int? maxLineLength = null;
var paths = new List<string>();
for (int i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "-h": case "--help": Console.WriteLine(Usage); return 0;
        case "--version": Console.WriteLine($"razorfmt {ToolVersion()}"); return 0;
        case "-w": case "--write": write = true; break;
        case "-c": case "--check": check = true; break;
        case "-d": case "--diff": diff = true; break;
        case "--tabs": tabs = true; break;
        case "--no-csharp": csharp = false; break;
        case "--keep-blanks": blanks = false; break;
        case "--split-tags": splitTags = true; break;
        case "--no-split-tags": splitTags = false; break;
        case "--wrap-attributes": wrapAttributes = true; break;
        case "--no-wrap-attributes": wrapAttributes = false; break;
        case "--split-code": splitCode = true; break;
        case "--no-split-code": splitCode = false; break;
        case "--max-line-length":
            if (++i >= args.Length || !int.TryParse(args[i], out int max) || max < 1)
            {
                Console.Error.WriteLine("razorfmt: --max-line-length needs a positive integer");
                return 2;
            }
            maxLineLength = max;
            break;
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
if (write && diff)
{
    Console.Error.WriteLine("razorfmt: --write and --diff cannot be combined");
    return 2;
}
if (write && paths.Count == 0)
{
    Console.Error.WriteLine("razorfmt: --write needs a file or directory");
    return 2;
}
if (paths.Count > 1 && !write && !check && !diff || paths.Any(Directory.Exists) && !write && !check && !diff)
{
    Console.Error.WriteLine("razorfmt: multiple paths and directories require --write, --check, or --diff");
    return 2;
}

var formatter = new RazorFormatter();
FormatterOptions Options(FormatterOptions basis) => basis with
{
    IndentSize = indentSize ?? basis.IndentSize,
    UseTabs = tabs || basis.UseTabs,
    FormatCSharp = csharp,
    NormalizeBlankLines = blanks,
    SplitTags = splitTags ?? basis.SplitTags,
    WrapAttributes = wrapAttributes ?? basis.WrapAttributes,
    MaxLineLength = maxLineLength ?? basis.MaxLineLength,
    SplitCode = splitCode ?? basis.SplitCode,
};

if (paths.Count == 0)
{
    // Console.In applies the console code page on Windows, which corrupts
    // non-ASCII bytes. Read the raw stream and decode it ourselves so stdin
    // keeps its BOM, encoding, and line endings like a file does.
    byte[] input;
    using (var stdin = Console.OpenStandardInput())
    using (var buffer = new MemoryStream())
    {
        stdin.CopyTo(buffer);
        input = buffer.ToArray();
    }

    DecodedFile decoded;
    try
    {
        decoded = SourceText.Decode(input);
    }
    catch (DecoderFallbackException)
    {
        Console.Error.WriteLine("razorfmt: stdin: not valid UTF-8/UTF-16 text; refusing to rewrite");
        return 3;
    }
    catch (InvalidDataException ex)
    {
        Console.Error.WriteLine($"razorfmt: stdin: {ex.Message}");
        return 3;
    }

    var result = formatter.Format(decoded.Text, Options(new FormatterOptions { NewLine = SourceText.DetectNewLine(decoded.Text) }));
    ReportDiagnostics(result);
    if (!result.Success) return 3;
    if (diff)
    {
        if (result.FormattedText == decoded.Text) return 0;
        Console.Out.Write(UnifiedDiff.Create(decoded.Text, result.FormattedText, "stdin", "stdin"));
        return 1;
    }
    if (check) return result.FormattedText == decoded.Text ? 0 : 1;
    using var stdout = Console.OpenStandardOutput();
    stdout.Write(SourceText.Encode(result.FormattedText, decoded));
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
            if (!ProjectFiles.IsRazorFile(file))
            {
                Console.Error.WriteLine($"razorfmt: only .razor and .cshtml files are supported: {file}");
                exit = Math.Max(exit, 2);
                continue;
            }
            DecodedFile decoded;
            try
            {
                decoded = SourceText.Decode(File.ReadAllBytes(file));
            }
            catch (DecoderFallbackException)
            {
                Console.Error.WriteLine($"razorfmt: {file}: not valid UTF-8/UTF-16 text; refusing to rewrite");
                exit = Math.Max(exit, 3);
                continue;
            }
            catch (InvalidDataException ex)
            {
                Console.Error.WriteLine($"razorfmt: {file}: {ex.Message}");
                exit = Math.Max(exit, 3);
                continue;
            }

            var original = decoded.Text;
            var result = formatter.Format(original, Options(EditorConfig.ForFile(file, original)));
            ReportDiagnostics(result, file);
            if (!result.Success) { exit = 3; continue; }

            bool changed = !string.Equals(original, result.FormattedText, StringComparison.Ordinal);
            if (write)
            {
                if (changed) SourceText.WriteAtomic(file, SourceText.Encode(result.FormattedText, decoded));
                Console.WriteLine(changed ? $"formatted {file}" : $"unchanged {file}");
            }
            else if (diff)
            {
                if (changed)
                {
                    Console.Out.Write(UnifiedDiff.Create(original, result.FormattedText, file, file));
                    exit = Math.Max(exit, 1);
                }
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

static string ToolVersion()
{
    var info = System.Reflection.Assembly.GetExecutingAssembly()
        .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
        .OfType<System.Reflection.AssemblyInformationalVersionAttribute>()
        .FirstOrDefault()?.InformationalVersion;
    if (!string.IsNullOrEmpty(info))
        return info.Split('+')[0];

    var version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
    return version is null ? "0.0.0" : $"{version.Major}.{version.Minor}.{version.Build}";
}
