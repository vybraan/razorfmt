using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Formatting;
using Microsoft.CodeAnalysis.Host.Mef;

namespace RazorFmt.Core.Formatting;

/// <summary>
/// Formats the C# inside a Razor <c>@code</c> / <c>@functions</c> body using Roslyn's
/// public <see cref="Formatter"/>. The body is wrapped in a synthetic class so member
/// declarations parse, formatted, then unwrapped. Returns lines relative to indent 0.
/// </summary>
internal sealed class CSharpBlockFormatter
{
    private const string WrapperName = "__RazorFmt__";
    private readonly AdhocWorkspace _workspace = new(MefHostServices.DefaultHost);

    public IReadOnlyList<string> Format(string body, FormatterOptions options)
    {
        // Normalise the incoming body so the synthetic class always parses.
        var normalized = body.Replace("\r\n", "\n").Replace("\r", "\n").Trim('\n');
        var source = $"class {WrapperName}\n{{\n{normalized}\n}}\n";

        var tree = CSharpSyntaxTree.ParseText(source);
        var root = tree.GetRoot();

        var formatOptions = _workspace.Options
            .WithChangedOption(FormattingOptions.UseTabs, LanguageNames.CSharp, options.UseTabs)
            .WithChangedOption(FormattingOptions.TabSize, LanguageNames.CSharp, options.IndentSize)
            .WithChangedOption(FormattingOptions.IndentationSize, LanguageNames.CSharp, options.IndentSize)
            .WithChangedOption(FormattingOptions.NewLine, LanguageNames.CSharp, "\n");

        var formatted = Formatter.Format(root, _workspace, formatOptions).ToFullString();
        return ExtractBody(formatted);
    }

    /// <summary>Pulls the lines between the synthetic class braces and removes the wrapper indent.</summary>
    private static IReadOnlyList<string> ExtractBody(string formatted)
    {
        var lines = formatted.Replace("\r\n", "\n").Split('\n');

        int open = Array.FindIndex(lines, l => l.TrimEnd() == "{");
        int close = -1;
        for (int i = lines.Length - 1; i >= 0; i--)
        {
            if (lines[i].TrimEnd() == "}") { close = i; break; }
        }
        if (open < 0 || close <= open) return Array.Empty<string>();

        var body = lines[(open + 1)..close].ToList();

        // Remove trailing blank lines introduced by the wrapper.
        while (body.Count > 0 && body[^1].Trim() == "") body.RemoveAt(body.Count - 1);

        // Strip the common leading indent (Roslyn indents members by one level).
        return Dedent(body);
    }

    private static IReadOnlyList<string> Dedent(IReadOnlyList<string> lines)
    {
        int min = int.MaxValue;
        foreach (var line in lines)
        {
            if (line.Trim() == "") continue;
            int n = 0;
            while (n < line.Length && line[n] == ' ') n++;
            if (n < min) min = n;
        }
        if (min is 0 or int.MaxValue) return lines;

        var result = new List<string>(lines.Count);
        foreach (var line in lines)
        {
            result.Add(line.Length >= min ? line[min..] : line.TrimStart());
        }
        return result;
    }
}
