using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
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

    /// <summary>
    /// Formatted body lines, relative to indent 0, plus a flag per line for
    /// lines that are inside a multi-line string literal. Those lines keep
    /// their exact whitespace because it is part of the string value.
    /// </summary>
    internal sealed record FormattedBody(IReadOnlyList<string> Lines, IReadOnlyList<bool> KeepIndent);

    private readonly AdhocWorkspace _workspace = new(MefHostServices.DefaultHost);

    public FormattedBody? Format(string body, FormatterOptions options)
    {
        var original = body.Replace("\r\n", "\n").Replace("\r", "\n").Trim('\n');
        var source = $"class {WrapperName}\n{{\n{original}\n}}\n";

        var tree = CSharpSyntaxTree.ParseText(source);
        if (tree.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error))
            return null;

        var root = tree.GetRoot();
        var formatted = options.SplitCode
            ? NormalizeCSharp(root, options)
            : Formatter.Format(root, _workspace, FormatOptions(options)).ToFullString();
        return NormalizeBody(ExtractBody(formatted), options, levels: 1);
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

    /// <summary>Formats a parsed C# syntax node and returns its single-line text.</summary>
    public string? FormatNode(SyntaxNode node, FormatterOptions options)
    {
        string formatted = Formatter.Format(node, _workspace, FormatOptions(options)).ToFullString().Trim();
        return formatted.Length == 0 ? null : formatted;
    }

    private const string StatementsBegin = "// __RAZORFMT_STATEMENTS_BEGIN__";
    private const string StatementsEnd = "// __RAZORFMT_STATEMENTS_END__";

    /// <summary>
    /// Formats a Razor <c>@{ ... }</c> body when it is pure C#. Returns null when
    /// the body contains markup or Razor syntax, so the caller can leave it alone.
    /// </summary>
    public FormattedBody? TryFormatStatements(string body, FormatterOptions options)
    {
        var normalized = body.Replace("\r\n", "\n").Replace("\r", "\n").Trim('\n');
        var source =
            $"class {WrapperName}\n{{\n    void M()\n    {{\n" +
            $"        {StatementsBegin}\n{normalized}\n        {StatementsEnd}\n" +
            "    }\n}\n";

        var tree = CSharpSyntaxTree.ParseText(source);
        if (tree.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error)) return null;

        var root = tree.GetRoot();
        var formatted = options.SplitCode
            ? NormalizeCSharp(root, options)
            : Formatter.Format(root, _workspace, FormatOptions(options)).ToFullString();

        var lines = ExtractMarkedBody(formatted);
        if (lines is null) return null;

        var result = NormalizeBody(lines, options, levels: 2);

        // Be conservative: formatting may only change whitespace.
        if (WithoutWhitespace(normalized) != WithoutWhitespace(string.Join("\n", result.Lines))) return null;
        return result;
    }

    private static IReadOnlyList<string>? ExtractMarkedBody(string formatted)
    {
        var lines = formatted.Replace("\r\n", "\n").Split('\n');
        int begin = Array.FindIndex(lines, l => l.Contains(StatementsBegin, StringComparison.Ordinal));
        int end = Array.FindIndex(lines, l => l.Contains(StatementsEnd, StringComparison.Ordinal));
        if (begin < 0 || end <= begin) return null;

        var body = lines[(begin + 1)..end].ToList();
        while (body.Count > 0 && body[^1].Trim().Length == 0) body.RemoveAt(body.Count - 1);
        return body;
    }

    private static string WithoutWhitespace(string value) =>
        new(value.Where(c => !char.IsWhiteSpace(c)).ToArray());

    private OptionSet FormatOptions(FormatterOptions options) =>
        _workspace.Options
            .WithChangedOption(FormattingOptions.UseTabs, LanguageNames.CSharp, options.UseTabs)
            .WithChangedOption(FormattingOptions.TabSize, LanguageNames.CSharp, options.IndentSize)
            .WithChangedOption(FormattingOptions.IndentationSize, LanguageNames.CSharp, options.IndentSize)
            .WithChangedOption(FormattingOptions.NewLine, LanguageNames.CSharp, "\n");

    private static string IndentUnit(FormatterOptions options) =>
        options.UseTabs ? "\t" : new string(' ', Math.Max(1, options.IndentSize));

    /// <summary>
    /// Normalizes twice because the first pass can leave spacing around a
    /// trailing comment that the second pass fixes.
    /// </summary>
    private static string NormalizeCSharp(SyntaxNode root, FormatterOptions options)
    {
        string unit = IndentUnit(options);
        string once = root.NormalizeWhitespace(unit, "\n").ToFullString();
        return CSharpSyntaxTree.ParseText(once).GetRoot()
            .NormalizeWhitespace(unit, "\n").ToFullString();
    }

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

        return body;
    }

    /// <summary>
    /// Removes the synthetic wrapper's indent and restores structural indentation
    /// from brace nesting. Continuation and unbraced statement lines sit one
    /// level deeper, and lines inside a multi-line string literal are left
    /// exactly as written.
    /// </summary>
    private static FormattedBody NormalizeBody(
        IReadOnlyList<string> lines,
        FormatterOptions options,
        int levels)
    {
        if (lines.Count == 0)
            return new FormattedBody(lines, Array.Empty<bool>());

        var keep = MarkMultilineStringLines(lines, levels);

        // Preprocessor directives conventionally keep their column.
        for (int i = 0; i < lines.Count; i++)
            if (lines[i].TrimStart().StartsWith('#')) keep[i] = true;

        string unit = options.UseTabs ? "\t" : new string(' ', Math.Max(1, options.IndentSize));
        string prefix = string.Concat(Enumerable.Repeat(unit, levels));

        var result = new string[lines.Count];
        for (int i = 0; i < lines.Count; i++)
        {
            result[i] = !keep[i] && lines[i].StartsWith(prefix, StringComparison.Ordinal)
                ? lines[i][prefix.Length..]
                : lines[i];
        }

        var floors = BraceFloors(result, levels);
        for (int i = 0; i < result.Length; i++)
        {
            if (keep[i] || result[i].Trim().Length == 0 || result[i].TrimStart().StartsWith('#'))
                continue;

            int level = floors[i];
            if (IsSingleStatementBody(result, keep, i) || IsContinuation(result, keep, i))
                level++;

            result[i] = Pad(unit, level) + result[i].TrimStart();
        }

        return new FormattedBody(result, keep);
    }

    /// <summary>True when a line continues the expression started on an earlier line.</summary>
    private static bool IsContinuation(IReadOnlyList<string> lines, IReadOnlyList<bool> keep, int index)
    {
        string current = lines[index].TrimStart();
        if (IsCommentLine(current)) return false;
        if (current.StartsWith("? ", StringComparison.Ordinal) ||
            current.StartsWith(":", StringComparison.Ordinal) ||
            current.StartsWith(".", StringComparison.Ordinal) ||
            current.StartsWith("&&", StringComparison.Ordinal) ||
            current.StartsWith("||", StringComparison.Ordinal) ||
            current.StartsWith("??", StringComparison.Ordinal) ||
            current.StartsWith("or ", StringComparison.Ordinal) ||
            current.StartsWith("and ", StringComparison.Ordinal))
            return true;

        for (int i = index - 1; i >= 0; i--)
        {
            if (keep[i] || lines[i].Trim().Length == 0) continue;
            if (IsCommentLine(lines[i])) continue;
            string previous = lines[i].TrimEnd();
            return previous.EndsWith("=>", StringComparison.Ordinal) ||
                   previous.EndsWith('=') ||
                   previous.EndsWith('+') ||
                   previous.EndsWith('-') ||
                   previous.EndsWith('*') ||
                   previous.EndsWith('/') ||
                   previous.EndsWith('%') ||
                   previous.EndsWith('&') ||
                   previous.EndsWith('|') ||
                   previous.EndsWith('?') ||
                   previous.EndsWith(':') ||
                   previous.EndsWith('(') ||
                   previous.EndsWith('[') ||
                   previous.EndsWith('.');
        }

        return false;
    }

    private static bool IsCommentLine(string line) =>
        line.StartsWith("//", StringComparison.Ordinal) ||
        line.StartsWith("/*", StringComparison.Ordinal) ||
        line.StartsWith("*", StringComparison.Ordinal);

    /// <summary>
    /// True when the previous line is an unbraced control-flow header, so this
    /// statement is its body and sits one level deeper.
    /// </summary>
    private static bool IsSingleStatementBody(IReadOnlyList<string> lines, IReadOnlyList<bool> keep, int index)
    {
        string current = lines[index].TrimStart();
        if (current.StartsWith('{') || IsCommentLine(current)) return false;

        for (int i = index - 1; i >= 0; i--)
        {
            if (keep[i] || lines[i].Trim().Length == 0) continue;
            if (IsCommentLine(lines[i].TrimStart())) continue;
            string previous = lines[i].Trim();
            if (previous.EndsWith('{') || previous.EndsWith(';') || previous.EndsWith('}')) return false;
            return previous == "else" ||
                   previous.StartsWith("else if", StringComparison.Ordinal) ||
                   previous.StartsWith("if (", StringComparison.Ordinal) ||
                   previous.StartsWith("for (", StringComparison.Ordinal) ||
                   previous.StartsWith("foreach (", StringComparison.Ordinal) ||
                   previous.StartsWith("while (", StringComparison.Ordinal) ||
                   previous.StartsWith("using (", StringComparison.Ordinal) ||
                   previous.StartsWith("lock (", StringComparison.Ordinal) ||
                   previous.StartsWith("catch (", StringComparison.Ordinal) ||
                   previous == "try" || previous == "finally" || previous == "do";
        }

        return false;
    }

    /// <summary>Minimum indent level implied by brace nesting on each line.</summary>
    private static int[] BraceFloors(IReadOnlyList<string> lines, int levels)
    {
        var floors = new int[lines.Count];
        if (lines.Count == 0) return floors;

        var (text, offset) = WrapForParse(lines, levels);
        var tree = CSharpSyntaxTree.ParseText(text);
        var perLine = new List<SyntaxToken>?[lines.Count];

        foreach (var token in tree.GetRoot().DescendantTokens())
        {
            if (!token.IsKind(SyntaxKind.OpenBraceToken) && !token.IsKind(SyntaxKind.CloseBraceToken))
                continue;
            if (token.Parent is InterpolationSyntax) continue;

            int line = tree.GetLineSpan(token.Span).StartLinePosition.Line - offset;
            if ((uint)line >= (uint)lines.Count) continue;
            (perLine[line] ??= new List<SyntaxToken>()).Add(token);
        }

        int depth = 0;
        for (int i = 0; i < lines.Count; i++)
        {
            var tokens = perLine[i];
            int leadingClose = 0;
            if (tokens is not null)
            {
                foreach (var token in tokens)
                {
                    if (token.IsKind(SyntaxKind.CloseBraceToken)) leadingClose++;
                    else break;
                }
            }
            floors[i] = Math.Max(0, depth - leadingClose);

            if (tokens is null) continue;
            foreach (var token in tokens)
                depth += token.IsKind(SyntaxKind.OpenBraceToken) ? 1 : -1;
            depth = Math.Max(0, depth);
        }

        return floors;
    }

    /// <summary>Wraps body lines in syntactically valid C# so the lexer sees real nesting.</summary>
    private static (string Text, int Offset) WrapForParse(IReadOnlyList<string> lines, int levels)
    {
        string body = string.Join("\n", lines);
        return levels >= 2
            ? ($"class {WrapperName}\n{{\n    void M()\n    {{\n{body}\n    }}\n}}\n", 4)
            : ($"class {WrapperName}\n{{\n{body}\n}}\n", 2);
    }

    private static string Pad(string unit, int level) =>
        level <= 0 ? "" : string.Concat(Enumerable.Repeat(unit, level));

    /// <summary>Marks every line that belongs to a multi-line string literal.</summary>
    private static bool[] MarkMultilineStringLines(IReadOnlyList<string> lines, int levels)
    {
        var keep = new bool[lines.Count];
        if (lines.Count == 0) return keep;

        var (text, offset) = WrapForParse(lines, levels);
        var tree = CSharpSyntaxTree.ParseText(text);
        var lineStarts = tree.GetText().Lines.Select(l => l.Start).ToArray();

        foreach (var token in tree.GetRoot().DescendantTokens())
        {
            if (token.Text.IndexOfAny(['\n', '\r']) < 0) continue;

            var span = tree.GetLineSpan(token.Span);
            int start = span.StartLinePosition.Line - offset;
            int end = Math.Min(span.EndLinePosition.Line - offset, lines.Count - 1);
            if (start < 0 || start >= lines.Count || end < start) continue;

            int from = start + 1;
            // If the literal starts at the first non-whitespace on its line,
            // the whole line is content rather than code.
            int absoluteStart = span.StartLinePosition.Line;
            if (absoluteStart < lineStarts.Length &&
                string.IsNullOrWhiteSpace(text[lineStarts[absoluteStart]..token.SpanStart]))
                from = start;

            for (int i = from; i <= end; i++) keep[i] = true;
        }

        return keep;
    }
}
