using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Formatting;
using Microsoft.CodeAnalysis.Host.Mef;
using Microsoft.CodeAnalysis.Options;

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

        var formatted = Formatter.Format(root, _workspace, FormatOptions(options)).ToFullString();
        return ExtractBody(formatted);
    }

    /// <summary>
    /// Formats one C# statement (used for the condition of a Razor header) and
    /// returns the text between its first pair of parentheses. Returns null when
    /// Roslyn cannot parse or format it, so callers can keep the original text.
    /// </summary>
    public string? FormatHeaderExpression(string statement, FormatterOptions options)
    {
        var node = SyntaxFactory.ParseStatement(statement);
        if (node.ContainsDiagnostics) return null;

        string formatted = Formatter.Format(node, _workspace, FormatOptions(options)).ToFullString();
        int open = formatted.IndexOf('(');
        int close = open < 0 ? -1 : FindMatchingParen(formatted, open);
        if (close < 0) return null;

        string inner = formatted[(open + 1)..close].Trim();
        return inner.Contains('\n') || inner.Contains('\r') ? null : inner;
    }

    /// <summary>
    /// Formats one C# expression (used for Razor <c>@( ... )</c> spans) on a
    /// single line. Returns null when Roslyn cannot parse it or would change
    /// anything except whitespace.
    /// </summary>
    public string? FormatExpression(string expression, FormatterOptions options)
    {
        var node = SyntaxFactory.ParseExpression(expression);
        if (node.ContainsDiagnostics) return null;

        string formatted = Formatter.Format(node, _workspace, FormatOptions(options)).ToFullString().Trim();
        if (formatted.Length == 0) return null;
        if (formatted.Contains('\n') || formatted.Contains('\r')) return null;
        if (WithoutWhitespace(formatted) != WithoutWhitespace(expression)) return null;
        return formatted;
    }

    private const string StatementsBegin = "// __RAZORFMT_STATEMENTS_BEGIN__";
    private const string StatementsEnd = "// __RAZORFMT_STATEMENTS_END__";

    /// <summary>
    /// Formats a Razor <c>@{ ... }</c> body when it is pure C#. Returns null when
    /// the body contains markup or Razor syntax, so the caller can leave it alone.
    /// </summary>
    public IReadOnlyList<string>? TryFormatStatements(string body, FormatterOptions options)
    {
        var normalized = body.Replace("\r\n", "\n").Replace("\r", "\n").Trim('\n');
        var source =
            $"class {WrapperName}\n{{\n    void M()\n    {{\n" +
            $"        {StatementsBegin}\n{normalized}\n        {StatementsEnd}\n" +
            "    }\n}\n";

        var tree = CSharpSyntaxTree.ParseText(source);
        if (tree.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error)) return null;

        var formatted = Formatter.Format(tree.GetRoot(), _workspace, FormatOptions(options)).ToFullString();
        var lines = ExtractMarkedBody(formatted);
        if (lines is null) return null;

        // Be conservative: formatting may only change whitespace.
        if (WithoutWhitespace(normalized) != WithoutWhitespace(string.Join("\n", lines))) return null;
        return lines;
    }

    private static IReadOnlyList<string>? ExtractMarkedBody(string formatted)
    {
        var lines = formatted.Replace("\r\n", "\n").Split('\n');
        int begin = Array.FindIndex(lines, l => l.Contains(StatementsBegin, StringComparison.Ordinal));
        int end = Array.FindIndex(lines, l => l.Contains(StatementsEnd, StringComparison.Ordinal));
        if (begin < 0 || end <= begin) return null;

        var body = lines[(begin + 1)..end].ToList();
        while (body.Count > 0 && body[^1].Trim().Length == 0) body.RemoveAt(body.Count - 1);
        return Dedent(body);
    }

    private static string WithoutWhitespace(string value) =>
        new(value.Where(c => !char.IsWhiteSpace(c)).ToArray());

    private OptionSet FormatOptions(FormatterOptions options) =>
        _workspace.Options
            .WithChangedOption(FormattingOptions.UseTabs, LanguageNames.CSharp, options.UseTabs)
            .WithChangedOption(FormattingOptions.TabSize, LanguageNames.CSharp, options.IndentSize)
            .WithChangedOption(FormattingOptions.IndentationSize, LanguageNames.CSharp, options.IndentSize)
            .WithChangedOption(FormattingOptions.NewLine, LanguageNames.CSharp, "\n");

    /// <summary>
    /// Finds the <c>)</c> matching the <c>(</c> at <paramref name="open"/>. Uses
    /// Roslyn's tokenizer so parentheses inside strings, chars and comments are ignored.
    /// </summary>
    internal static int FindMatchingParen(string text, int open)
    {
        int depth = 0;
        foreach (var token in SyntaxFactory.ParseTokens(text[open..]))
        {
            if (token.IsKind(SyntaxKind.OpenParenToken)) depth++;
            else if (token.IsKind(SyntaxKind.CloseParenToken))
            {
                depth--;
                if (depth == 0) return open + token.SpanStart;
            }
        }
        return -1;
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
            while (n < line.Length && line[n] is ' ' or '\t') n++;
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
