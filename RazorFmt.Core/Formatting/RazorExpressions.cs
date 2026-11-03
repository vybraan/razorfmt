using System.Text;

namespace RazorFmt.Core.Formatting;

/// <summary>
/// Formats explicit Razor expressions (<c>@( ... )</c>) in markup with Roslyn.
/// Only spans that close on the same line are touched, escaped <c>@@(</c> is
/// left alone, and the surrounding markup is preserved exactly.
/// </summary>
internal static class RazorExpressions
{
    /// <summary>
    /// A multi-line <c>@( ... )</c> expression. Columns are 0-based offsets in
    /// their line; <see cref="StartColumn"/> points at the <c>@</c> and
    /// <see cref="EndColumn"/> at the closing <c>)</c>.
    /// </summary>
    internal sealed record ExpressionSpan(int StartLine, int StartColumn, int EndLine, int EndColumn);

    /// <summary>
    /// Finds expressions whose closing <c>)</c> is on a later line. Their body
    /// is C# the line scanner cannot interpret, so callers treat the lines as
    /// opaque. Both explicit <c>@( ... )</c> and implicit calls such as
    /// <c>@Foo(</c> are covered. Expressions inside code blocks, comments, raw
    /// elements, or an unfinished tag are skipped.
    /// </summary>
    internal static List<ExpressionSpan> FindMultilineSpans(
        string[] lines,
        IReadOnlyList<CodeBlock> blocks,
        List<FormatterDiagnostic> diagnostics)
    {
        var spans = new List<ExpressionSpan>();
        var text = string.Join("\n", lines);
        if (!text.Contains('@')) return spans;

        var starts = CodeBlocks.LineStarts(lines);
        var skip = CommentLines(lines);
        var raw = CodeBlocks.FindRawLines(lines);
        foreach (var block in blocks)
            for (int i = block.OpenLine; i <= block.CloseLine && i < skip.Length; i++) skip[i] = true;

        int pos = 0;
        while (pos < text.Length)
        {
            int at = text.IndexOf('@', pos);
            if (at < 0) break;

            // "@@" is Razor's escaped literal '@', not an expression.
            if (at + 1 < text.Length && text[at + 1] == '@') { pos = at + 2; continue; }
            if (at > 0 && text[at - 1] == '@') { pos = at + 1; continue; }

            int startLine = CodeBlocks.LineOfOffset(starts, at);
            if (skip[startLine] || raw[startLine]) { pos = at + 1; continue; }

            int open;
            if (at + 1 < text.Length && text[at + 1] == '(')
            {
                open = at + 1;
            }
            else
            {
                int nameEnd = ReadExpressionName(text, at + 1);
                if (nameEnd < 0) { pos = at + 1; continue; }

                // "@await Foo(" puts whitespace between the keyword and the call.
                int afterName = nameEnd;
                if (nameEnd < text.Length && char.IsWhiteSpace(text[nameEnd]) &&
                    text[(at + 1)..nameEnd] == "await")
                {
                    while (afterName < text.Length && char.IsWhiteSpace(text[afterName])) afterName++;
                    int awaited = ReadExpressionName(text, afterName);
                    if (awaited < 0) { pos = at + 1; continue; }
                    afterName = awaited;
                }

                if (afterName >= text.Length || text[afterName] != '(') { pos = at + 1; continue; }

                // Control-flow headers are handled line by line elsewhere.
                string lineText = lines[startLine].Trim();
                int leading = lines[startLine].Length - lines[startLine].TrimStart().Length;
                if (RazorHeaders.TryFindStart(lineText, out _, out int headerOpen) &&
                    afterName == starts[startLine] + leading + headerOpen)
                {
                    pos = afterName + 1;
                    continue;
                }
                open = afterName;
            }

            int close = CSharpBlockFormatter.FindMatchingParen(text, open);
            if (close < 0)
            {
                diagnostics.Add(new FormatterDiagnostic("RF026", "Unterminated Razor expression", startLine + 1));
                break;
            }

            int endLine = CodeBlocks.LineOfOffset(starts, close);
            int startColumn = at - starts[startLine];
            if (endLine > startLine && !StartsInsideTag(lines[startLine][..startColumn]))
                spans.Add(new ExpressionSpan(startLine, startColumn, endLine, close - starts[endLine]));
            pos = close + 1;
        }
        return spans;
    }

    /// <summary>
    /// Reads a dotted expression name (<c>Foo</c>, <c>Model.Items</c>) starting
    /// at <paramref name="start"/>. Returns the index just past it, or -1.
    /// </summary>
    private static int ReadExpressionName(string text, int start)
    {
        if (start >= text.Length || (!char.IsLetter(text[start]) && text[start] != '_'))
            return -1;

        int i = start;
        while (true)
        {
            while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_')) i++;
            if (i < text.Length && text[i] == '.') { i++; continue; }
            return i;
        }
    }


    /// <summary>Maps every line in a span to that span for quick lookup.</summary>
    internal static ExpressionSpan?[] MapToLines(int lineCount, IReadOnlyList<ExpressionSpan> spans)
    {
        var map = new ExpressionSpan?[lineCount];
        foreach (var span in spans)
            for (int i = span.StartLine; i <= span.EndLine && i < lineCount; i++) map[i] = span;
        return map;
    }

    /// <summary>
    /// Marks lines that contain or continue a Razor or HTML comment. A line
    /// where a comment merely starts is marked too, which only makes detection
    /// more conservative.
    /// </summary>
    internal static bool[] CommentLines(string[] lines)
    {
        var skip = new bool[lines.Length];
        bool razor = false, html = false;
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i];
            if (razor)
            {
                skip[i] = true;
                if (line.Contains("*@", StringComparison.Ordinal)) razor = false;
                continue;
            }
            if (html)
            {
                skip[i] = true;
                if (line.Contains("-->", StringComparison.Ordinal)) html = false;
                continue;
            }

            int r = line.IndexOf("@*", StringComparison.Ordinal);
            int h = line.IndexOf("<!--", StringComparison.Ordinal);
            if (r >= 0 && (h < 0 || r < h))
            {
                skip[i] = true;
                if (line.IndexOf("*@", r + 2, StringComparison.Ordinal) < 0) razor = true;
            }
            else if (h >= 0)
            {
                skip[i] = true;
                if (line.IndexOf("-->", h + 4, StringComparison.Ordinal) < 0) html = true;
            }
        }
        return skip;
    }

    // A '<' left open at the end of the prefix means the expression starts
    // inside an attribute value, where the tag boundary is also unresolved.
    private static bool StartsInsideTag(string prefix)
    {
        int lt = prefix.LastIndexOf('<');
        return lt >= 0 && lt > prefix.LastIndexOf('>');
    }
    /// <summary>
    /// Finds same-line explicit <c>@( ... )</c> and implicit <c>@Foo( ... )</c>
    /// spans, ignoring escaped <c>@@</c>. The span covers the <c>@</c> through
    /// the closing <c>)</c>, so markup-like text in their C# is not scanned.
    /// </summary>
    internal static List<(int Start, int End)> FindSpans(string line)
    {
        var spans = new List<(int Start, int End)>();
        if (!line.Contains('@')) return spans;

        int pos = 0;
        while (pos < line.Length)
        {
            int at = line.IndexOf('@', pos);
            if (at < 0) break;
            if (at + 1 >= line.Length) break;
            if (line[at + 1] == '@') { pos = at + 2; continue; }

            int open;
            if (line[at + 1] == '(')
            {
                open = at + 1;
            }
            else
            {
                int nameEnd = ReadExpressionName(line, at + 1);
                if (nameEnd < 0) { pos = at + 1; continue; }

                int afterName = nameEnd;
                if (nameEnd < line.Length && char.IsWhiteSpace(line[nameEnd]) &&
                    line[(at + 1)..nameEnd] == "await")
                {
                    while (afterName < line.Length && char.IsWhiteSpace(line[afterName])) afterName++;
                    int awaited = ReadExpressionName(line, afterName);
                    if (awaited < 0) { pos = at + 1; continue; }
                    afterName = awaited;
                }

                if (afterName >= line.Length || line[afterName] != '(') { pos = at + 1; continue; }

                // Control-flow headers are tracked as blocks, not expressions.
                if (RazorHeaders.TryFindStart(line, out _, out int headerOpen) && headerOpen == afterName)
                {
                    pos = afterName + 1;
                    continue;
                }
                open = afterName;
            }

            int close = CSharpBlockFormatter.FindMatchingParen(line, open);
            if (close < 0) { pos = at + 1; continue; }

            spans.Add((at, close));
            pos = close + 1;
        }
        return spans;
    }

    public static string Format(string line, CSharpBlockFormatter formatter, FormatterOptions options)
    {
        if (!line.Contains("@(", StringComparison.Ordinal)) return line;

        var result = new StringBuilder(line.Length);
        int pos = 0;

        while (true)
        {
            int at = line.IndexOf("@(", pos, StringComparison.Ordinal);
            if (at < 0) break;

            // "@@(" is Razor's escaped literal '@', not an expression.
            if (at > 0 && line[at - 1] == '@')
            {
                result.Append(line, pos, at + 2 - pos);
                pos = at + 2;
                continue;
            }

            int open = at + 1;
            int close = CSharpBlockFormatter.FindMatchingParen(line, open);
            if (close < 0) break;

            string inner = line[(open + 1)..close];
            string? formatted = inner.Length == 0 ? null : formatter.FormatExpression(inner, options);

            result.Append(line, pos, open + 1 - pos);
            result.Append(formatted ?? inner);
            result.Append(')');
            pos = close + 1;
        }

        result.Append(line, pos, line.Length - pos);
        return result.ToString();
    }
}
