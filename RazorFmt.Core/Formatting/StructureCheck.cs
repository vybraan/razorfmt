namespace RazorFmt.Core.Formatting;

// A bounded safety check for the markup/standalone braces the indenter understands.
// This is NOT a Razor parser: it deliberately ignores embedded C# and text-only lines.
internal static class StructureCheck
{
    // Keep in sync with RazorFormatter.OptionalGroup.
    private static readonly HashSet<string> OptionalEndTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "li", "p", "dt", "dd", "option", "optgroup", "tr", "td", "th",
        "thead", "tbody", "tfoot", "colgroup", "rt", "rp"
    };

    public static void Check(
        string[] lines,
        IReadOnlyList<CodeBlock> blocks,
        IReadOnlyList<RazorExpressions.ExpressionSpan> spans,
        List<FormatterDiagnostic> errors)
    {
        var tags = new Stack<(string Name, int Line)>();
        var braces = new Stack<int>();
        var skipped = new bool[lines.Length];
        foreach (var block in blocks)
            for (int i = block.OpenLine; i <= block.CloseLine; i++) skipped[i] = true;
        var lineSpans = RazorExpressions.MapToLines(lines.Length, spans);

        bool razorComment = false, htmlComment = false;
        string? raw = null;
        string? pending = null;
        int pendingLine = 0;

        for (int line = 0; line < lines.Length; line++)
        {
            if (skipped[line]) continue;
            var text = lines[line].Trim();
            if (razorComment)
            {
                if (text.Contains("*@", StringComparison.Ordinal)) razorComment = false;
                continue;
            }
            if (text.StartsWith("@*", StringComparison.Ordinal))
            {
                razorComment = !text.Contains("*@", StringComparison.Ordinal);
                continue;
            }
            if (htmlComment)
            {
                if (text.Contains("-->", StringComparison.Ordinal)) htmlComment = false;
                continue;
            }
            if (text.StartsWith("<!--", StringComparison.Ordinal))
            {
                htmlComment = !text.Contains("-->", StringComparison.Ordinal);
                continue;
            }
            if (raw is not null)
            {
                int close = text.IndexOf("</" + raw, StringComparison.OrdinalIgnoreCase);
                if (close < 0) continue;
                raw = null;
                // Raw content before the closing tag is opaque; scan from the tag on.
                text = text[close..];
            }

            // Lines between the ends of a multiline @( ... ) expression are C#,
            // not Razor. Only the markup before '@(' and after ')' is scanned.
            var expression = lineSpans[line];
            if (pending is null && expression is not null)
            {
                if (line > expression.StartLine && line < expression.EndLine) continue;
                string rawLine = lines[line];
                if (line == expression.StartLine)
                    text = rawLine[..Math.Min(expression.StartColumn, rawLine.Length)].Trim();
                else
                    text = rawLine[Math.Min(expression.EndColumn + 1, rawLine.Length)..].Trim();
            }

            // A control-flow header whose '(...)' spans lines is one logical line:
            // its trailing brace (if any) still opens a Razor block.
            if (pending is null &&
                RazorHeaders.TryFindStart(text, out _, out int headerOpen) &&
                CSharpBlockFormatter.FindMatchingParen(text, headerOpen) < 0)
            {
                if (text.StartsWith("} else", StringComparison.Ordinal))
                {
                    if (braces.Count == 0)
                        errors.Add(new FormatterDiagnostic("RF022", "Unmatched closing brace", line + 1));
                    else braces.Pop();
                }

                int end = RazorHeaders.FindSpanEnd(lines, line, headerOpen, out _);
                if (end < 0)
                {
                    errors.Add(new FormatterDiagnostic("RF026", "Unterminated Razor header", line + 1));
                    break;
                }

                if (lines[end].TrimEnd().EndsWith('{')) braces.Push(end + 1);
                line = end;
                continue;
            }

            if (pending is null && text.StartsWith("@:", StringComparison.Ordinal))
                continue;

            if (pending is null)
            {
                // Track only standalone Razor control-flow braces. Inline C# and
                // attribute expressions need a real Razor parser to validate.
                if (IsClosingBraceLine(text))
                {
                    if (braces.Count == 0)
                        errors.Add(new FormatterDiagnostic("RF022", "Unmatched closing brace", line + 1));
                    else braces.Pop();
                }
                if (OpensRazorBrace(text) || (braces.Count > 0 && OpensCSharpBrace(text)))
                    braces.Push(line + 1);
            }

            // Markup can have several tags per line. Scan markup lines, Razor
            // block lines with inline markup, template lines, and pending tags.
            bool template = text.Contains("@<", StringComparison.Ordinal);
            if (pending is null && !text.StartsWith('<') && !RazorHeaders.StartsBlock(text) && !template) continue;
            string scan = text;
            if (RazorHeaders.TryFindStart(text, out _, out int scanOpen))
            {
                int scanClose = CSharpBlockFormatter.FindMatchingParen(text, scanOpen);
                if (scanClose > scanOpen)
                    scan = text[..scanOpen] +
                        new string(' ', scanClose + 1 - scanOpen) +
                        text[(scanClose + 1)..];
            }
            string markup = pending is null ? scan : pending + "\n" + scan;
            int startLine = pending is null ? line + 1 : pendingLine;
            pending = null;
            var expressions = RazorExpressions.FindSpans(markup);
            int span = 0;
            int pos = 0;
            while (pos < markup.Length)
            {
                if (markup[pos] != '<') { pos++; continue; }

                int lt = pos;

                // '<' inside a Razor expression is C#, not markup.
                while (span < expressions.Count && expressions[span].End < lt) span++;
                if (span < expressions.Count && lt > expressions[span].Start)
                {
                    pos = expressions[span].End + 1;
                    continue;
                }

                if (markup.AsSpan(lt).StartsWith("<!--"))
                {
                    int end = markup.IndexOf("-->", lt + 4, StringComparison.Ordinal);
                    if (end < 0) { htmlComment = true; break; }
                    pos = end + 3;
                    continue;
                }
                int nameAt = lt + 1;
                bool closing = nameAt < markup.Length && markup[nameAt] == '/';
                if (closing) nameAt++;
                if (nameAt >= markup.Length || !char.IsLetter(markup[nameAt]))
                {
                    pos = lt + 1;
                    continue;
                }
                int endName = nameAt;
                while (endName < markup.Length && (char.IsLetterOrDigit(markup[endName]) || markup[endName] is '.' or '_' or '-' or ':')) endName++;
                string name = markup[nameAt..endName];

                // A '<' glued to text is a C# generic (List<Item>) unless the
                // same line also closes it (hello<span>x</span>). "@<tag>" is a
                // Razor template start.
                char prev = lt > 0 ? markup[lt - 1] : '\0';
                bool openingStart = lt == 0 || char.IsWhiteSpace(prev) || prev is '>' or '"' or '\'' or '=' or '@';
                if (!closing && !openingStart &&
                    markup.IndexOf("</" + name, endName, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    pos = lt + 1;
                    continue;
                }

                int gt = TagEnd(markup, endName, expressions);
                if (gt < 0)
                {
                    pending = markup[lt..];
                    pendingLine = startLine;
                    break;
                }
                pos = gt + 1;

                // <text> is a Razor pseudo-element: it emits its children and
                // has no markup nesting of its own.
                if (string.Equals(name, "text", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (closing)
                {
                    if (OptionalEndTags.Contains(name)) continue;
                    if (tags.Count == 0 || !string.Equals(tags.Peek().Name, name, StringComparison.OrdinalIgnoreCase))
                        errors.Add(new FormatterDiagnostic("RF020", "Unexpected closing </" + name + ">", startLine));
                    else tags.Pop();
                }
                else if (!RazorFormatter.VoidElements.Contains(name) && markup[gt - 1] != '/' && !OptionalEndTags.Contains(name))
                {
                    tags.Push((name, startLine));
                    if (name.Equals("pre", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("textarea", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("script", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("style", StringComparison.OrdinalIgnoreCase))
                    {
                        raw = name;
                        // A same-line close is already handled in this loop.
                        if (markup.Contains("</" + name, StringComparison.OrdinalIgnoreCase)) raw = null;
                        else break;
                    }
                }
            }
        }

        if (pending is not null)
            errors.Add(new FormatterDiagnostic("RF023", "Unterminated markup tag", pendingLine));
        if (razorComment || htmlComment)
            errors.Add(new FormatterDiagnostic("RF024", "Unterminated comment"));
        foreach (var tag in tags)
            errors.Add(new FormatterDiagnostic("RF021", "Unclosed <" + tag.Name + ">", tag.Line));
        foreach (var brace in braces)
            errors.Add(new FormatterDiagnostic("RF025", "Unclosed Razor brace", brace));
    }

    /// <summary>
    /// A line closes a Razor block when it starts with <c>}</c> followed by the
    /// end of the line, <c>else</c>, a terminator, or a comment. This covers
    /// <c>}</c>, <c>} else if (...)</c>, <c>} // end foreach</c> and <c>},</c>.
    /// </summary>
    internal static bool IsClosingBraceLine(string text)
    {
        if (text.Length == 0 || text[0] != '}') return false;
        if (text.Length == 1) return true;
        // A block close can be followed by C# continuation punctuation
        // (`}.Where(...)`, `};`, `},`) or a Razor/markup token. It cannot be
        // followed by another identifier without a separator.
        char next = text[1];
        return !char.IsLetterOrDigit(next) && next != '_' && next != '{';
    }

    /// <summary>
    /// A line opens a Razor block when it is a standalone brace, or ends with
    /// <c>{</c> after a Razor keyword (including <c>else</c>, <c>try</c>,
    /// <c>catch</c> and <c>finally</c>).
    /// </summary>
    private static bool OpensRazorBrace(string text) =>
        text.Length > 0 &&
        (text == "{" ||
         (text.EndsWith('{') &&
          (text[0] == '@' || text[0] == '}' || RazorHeaders.StartsBlock(text))));

    private static readonly string[] CSharpHeaderKeywords =
    {
        "if", "foreach", "for", "while", "switch", "using", "lock",
    };

    /// <summary>
    /// Inside a Razor brace block, a plain C# statement such as
    /// <c>foreach (var x in xs) {</c> or <c>do {</c> also opens a brace. The
    /// keyword must be followed by a complete <c>(...)</c> header, so text like
    /// <c>for all {</c> does not match.
    /// </summary>
    private static bool OpensCSharpBrace(string text)
    {
        if (!text.EndsWith('{')) return false;
        if (text == "do {" || text == "do{") return true;

        foreach (var keyword in CSharpHeaderKeywords)
        {
            if (!text.StartsWith(keyword, StringComparison.Ordinal)) continue;
            int at = keyword.Length;
            while (at < text.Length && char.IsWhiteSpace(text[at])) at++;
            if (at >= text.Length || text[at] != '(') continue;

            int close = CSharpBlockFormatter.FindMatchingParen(text, at);
            return close > at && text[(close + 1)..^1].Trim().Length == 0;
        }
        return false;
    }

    private static int TagEnd(
        string text,
        int from,
        IReadOnlyList<(int Start, int End)> expressions)
    {
        int span = 0;
        char quote = '\0';
        for (int i = from; i < text.Length; i++)
        {
            // C# inside a Razor expression is opaque: its quotes and '>' do
            // not close the tag.
            while (span < expressions.Count && expressions[span].End < i) span++;
            if (span < expressions.Count && i >= expressions[span].Start && i <= expressions[span].End)
            {
                i = expressions[span].End;
                continue;
            }

            char c = text[i];
            if (quote != '\0') { if (c == quote) quote = '\0'; }
            else if (c is '\'' or '"') quote = c;
            else if (c == '>') return i;
        }
        return -1;
    }
}
