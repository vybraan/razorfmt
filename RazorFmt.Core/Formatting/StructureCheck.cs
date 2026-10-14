namespace RazorFmt.Core.Formatting;

// A bounded safety check for the markup/standalone braces the indenter understands.
// This is NOT a Razor parser: it deliberately ignores embedded C# and text-only lines.
internal static class StructureCheck
{
    private static readonly HashSet<string> OptionalEndTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "li", "p", "dt", "dd", "option", "optgroup", "tr", "td", "th",
        "thead", "tbody", "tfoot", "colgroup", "rt", "rp"
    };

    public static void Check(string[] lines, IReadOnlyList<CodeBlock> blocks, List<FormatterDiagnostic> errors)
    {
        var tags = new Stack<(string Name, int Line)>();
        var braces = new Stack<int>();
        var skipped = new bool[lines.Length];
        foreach (var block in blocks)
            for (int i = block.OpenLine; i <= block.CloseLine; i++) skipped[i] = true;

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
                if (text.Contains("</" + raw, StringComparison.OrdinalIgnoreCase))
                    raw = null;
                else continue;
            }

            if (pending is null)
            {
                // Track only standalone Razor control-flow braces. Inline C# and
                // attribute expressions need a real Razor parser to validate.
                if (text == "}" || text.StartsWith("} else", StringComparison.Ordinal))
                {
                    if (braces.Count == 0)
                        errors.Add(new FormatterDiagnostic("RF022", "Unmatched closing brace", line + 1));
                    else braces.Pop();
                }
                if (text == "{" || (text.StartsWith('@') && text.EndsWith('{')) ||
                    text.StartsWith("} else", StringComparison.Ordinal) && text.EndsWith('{'))
                    braces.Push(line + 1);
            }

            // Markup can have several tags per line. Only scan lines which start
            // as markup, plus a pending multiline opening tag.
            if (pending is null && !text.StartsWith('<')) continue;
            string markup = pending is null ? text : pending + "\n" + text;
            int startLine = pending is null ? line + 1 : pendingLine;
            pending = null;
            int pos = 0;
            while (pos < markup.Length)
            {
                int lt = markup.IndexOf('<', pos);
                if (lt < 0) break;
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
                int gt = TagEnd(markup, endName);
                if (gt < 0)
                {
                    pending = markup[lt..];
                    pendingLine = startLine;
                    break;
                }
                pos = gt + 1;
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

    private static int TagEnd(string text, int from)
    {
        char quote = '\0';
        for (int i = from; i < text.Length; i++)
        {
            char c = text[i];
            if (quote != '\0') { if (c == quote) quote = '\0'; }
            else if (c is '\'' or '"') quote = c;
            else if (c == '>') return i;
        }
        return -1;
    }
}
