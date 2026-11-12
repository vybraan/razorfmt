using System.Text;

namespace RazorFmt.Core.Formatting;

/// <summary>A discovered <c>@code</c> / <c>@functions</c> block.</summary>
/// <param name="OpenLine">Index of the line containing the directive.</param>
/// <param name="BraceLine">Index of the line containing the opening <c>{</c>.</param>
/// <param name="CloseLine">Index of the line containing the matching <c>}</c>.</param>
/// <param name="Body">Roslyn-formatted body lines, relative to indent 0.</param>
/// <param name="KeepIndent">
/// Per body line: true when the line is inside a multi-line string literal and
/// must keep its exact whitespace instead of receiving the block indent.
/// </param>
/// <param name="OpenText">
/// The opening brace line truncated after <c>{</c>. Anything that followed the
/// brace belongs to <paramref name="Body"/>, so an inline block can be expanded.
/// </param>
internal sealed record CodeBlock(
    int OpenLine,
    int BraceLine,
    int CloseLine,
    IReadOnlyList<string> Body,
    IReadOnlyList<bool> KeepIndent,
    string OpenText,
    bool Preserve = false);

internal static class CodeBlocks
{
    public static List<CodeBlock> Find(
        string[] lines,
        CSharpBlockFormatter formatter,
        FormatterOptions options,
        List<FormatterDiagnostic> diagnostics,
        Func<string, IReadOnlyList<string>?>? formatMarkup = null)
    {
        var result = new List<CodeBlock>();
        var starts = LineStarts(lines);
        var text = string.Join("\n", lines);
        var rawLines = FindRawLines(lines);

        for (int i = 0; i < lines.Length; i++)
        {
            if (rawLines[i]) continue;

            var t = lines[i].TrimStart();
            bool isDirective = IsCodeDirective(t);
            bool isRazorBlock = !isDirective && t.StartsWith("@{", StringComparison.Ordinal);
            if (!isDirective && !isRazorBlock) continue;

            if (!TryFindBrace(lines, starts, i, out int braceLine, out int braceCol))
            {
                if (isDirective)
                    diagnostics.Add(new FormatterDiagnostic("RF010", "Could not find opening brace for @code/@functions block", i + 1));
                continue;
            }

            int openOffset = starts[braceLine] + braceCol;
            if (!TryFindMatchingBrace(text, openOffset, out int closeOffset))
            {
                if (isDirective)
                    diagnostics.Add(new FormatterDiagnostic("RF011", "Unclosed @code/@functions block", i + 1));
                continue;
            }

            int closeLine = LineOfOffset(starts, closeOffset);
            // The emitter writes the closing brace on its own line. Content after
            // it would be discarded, so reject that shape instead of guessing.
            int afterClose = closeOffset - starts[closeLine] + 1;
            if (lines[closeLine][afterClose..].Trim().Length != 0)
            {
                if (isDirective)
                    diagnostics.Add(new FormatterDiagnostic("RF013", "Trailing content after @code/@functions is not supported", i + 1));
                continue;
            }

            var bodyText = text[(openOffset + 1)..closeOffset];

            CSharpBlockFormatter.FormattedBody? body;
            try
            {
                // @code bodies may contain Razor templates (@<div> ... </div>),
                // which are not C#. Mask each template, format the remaining C#
                // with Roslyn, then reinsert the formatted template markup.
                if (isDirective && bodyText.Contains("@<", StringComparison.Ordinal))
                {
                    body = null;
                    bool ambiguous = false;
                    if (formatMarkup is not null)
                        body = TryFormatTemplates(bodyText, formatter, options, formatMarkup, out ambiguous);
                    if (body is null)
                    {
                        if (formatMarkup is not null && ambiguous)
                            diagnostics.Add(new FormatterDiagnostic("RF027", "Could not resolve @code template boundaries; block preserved", i + 1));
                        result.Add(new CodeBlock(
                            i, braceLine, closeLine,
                            Array.Empty<string>(), Array.Empty<bool>(), "", Preserve: true));
                        i = closeLine;
                        continue;
                    }
                }
                else if (isRazorBlock)
                {
                    // Only pure C# bodies are formatted; mixed Razor/markup
                    // bodies fall through to the normal line indenter.
                    var formatted = formatter.TryFormatStatements(bodyText, options);
                    if (formatted is null)
                    {
                        // Inline mixed code/markup has no reliable line boundary.
                        if (braceLine == closeLine)
                            diagnostics.Add(new FormatterDiagnostic("RF013", "Inline @{ } with markup is not supported", i + 1));
                        continue;
                    }
                    body = formatted;
                }
                else
                {
                    body = formatter.Format(bodyText, options);
                }
            }
            catch (Exception ex)
            {
                if (!isDirective) continue;
                diagnostics.Add(new FormatterDiagnostic("RF012", "Roslyn failed to format @code block: " + ex.Message, i + 1));
                continue;
            }

            // Unparseable or token-changing output is never written.
            if (body is null ||
                (!isRazorBlock &&
                 WithoutWhitespace(bodyText) != WithoutWhitespace(string.Join("\n", body.Lines))))
            {
                result.Add(new CodeBlock(
                    i, braceLine, closeLine,
                    Array.Empty<string>(), Array.Empty<bool>(), "", Preserve: true));
                i = closeLine;
                continue;
            }

            result.Add(new CodeBlock(
                i,
                braceLine,
                closeLine,
                body.Lines,
                body.KeepIndent,
                lines[braceLine][..(braceCol + 1)].Trim()));
            i = closeLine; // continue after the block
        }

        return result;
    }

    private static string WithoutWhitespace(string value) =>
        new(value.Where(c => !char.IsWhiteSpace(c)).ToArray());

    /// <summary>
    /// Formats an <c>@code</c> body that contains Razor templates. Each top-level
    /// <c>@&lt;tag&gt;...&lt;/tag&gt;</c> span is replaced with a C# identifier,
    /// the remaining C# is formatted by Roslyn, and the formatted markup is put
    /// back. Returns null when the block must be left alone;
    /// <paramref name="ambiguous"/> is true when a template boundary itself is
    /// unclear rather than the result being unsupported.
    /// </summary>
    private static CSharpBlockFormatter.FormattedBody? TryFormatTemplates(
        string bodyText,
        CSharpBlockFormatter formatter,
        FormatterOptions options,
        Func<string, IReadOnlyList<string>?> formatMarkup,
        out bool ambiguous)
    {
        ambiguous = false;
        var spans = FindTemplateSpans(bodyText);
        if (spans is null)
        {
            ambiguous = true;
            return null;
        }
        // Every @< was inside a string or comment, so this is ordinary C#.
        if (spans.Count == 0) return formatter.Format(bodyText, options);

        var templates = new List<IReadOnlyList<string>>(spans.Count);
        var skeleton = new StringBuilder(bodyText.Length);
        int last = 0;
        for (int index = 0; index < spans.Count; index++)
        {
            var (start, end) = spans[index];
            if (start < last) return null;

            string placeholder = $"__RAZORFMT_TEMPLATE_{index}__";
            if (bodyText.Contains(placeholder, StringComparison.Ordinal)) return null;

            string template = bodyText[start..end];
            // Template markup may contain C# code blocks. A multi-line C# string
            // there would need keep-indent handling that this path does not carry.
            if (template.Contains("@\"", StringComparison.Ordinal) ||
                template.Contains("\"\"\"", StringComparison.Ordinal))
                return null;

            // @<></> is Razor's empty fragment; the markup formatter does not
            // have a tag name to work with, so keep it on one line.
            IReadOnlyList<string>? markup = template.StartsWith("@<>", StringComparison.Ordinal)
                ? new[] { template[1..] }
                : formatMarkup(template[1..]);
            if (markup is null || markup.Count == 0) return null;
            templates.Add(markup);

            skeleton.Append(bodyText, last, start - last);
            skeleton.Append(placeholder);
            last = end;
        }
        skeleton.Append(bodyText, last, bodyText.Length - last);

        var formatted = formatter.Format(skeleton.ToString(), options);
        if (formatted is null) return null;

        var lines = new List<string>(formatted.Lines.Count);
        var keep = new List<bool>(formatted.Lines.Count);
        for (int i = 0; i < formatted.Lines.Count; i++)
        {
            string line = formatted.Lines[i];
            bool lineKeep = i < formatted.KeepIndent.Count && formatted.KeepIndent[i];

            for (int t = 0; t < templates.Count; t++)
            {
                string placeholder = $"__RAZORFMT_TEMPLATE_{t}__";
                int at = line.IndexOf(placeholder, StringComparison.Ordinal);
                if (at < 0) continue;

                int lineStart = at == 0 ? 0 : line.LastIndexOf('\n', at - 1) + 1;
                string baseIndent = LeadingWhitespace(line[lineStart..at]);
                string replacement = "@" + templates[t][0];
                for (int l = 1; l < templates[t].Count; l++)
                {
                    replacement += "\n" +
                        (templates[t][l].Length == 0 ? "" : baseIndent) +
                        templates[t][l];
                }
                line = line[..at] + replacement + line[(at + placeholder.Length)..];
            }

            var parts = line.Split('\n');
            for (int p = 0; p < parts.Length; p++)
            {
                lines.Add(parts[p]);
                keep.Add(p == 0 && lineKeep);
            }
        }

        if (WithoutWhitespace(bodyText) != WithoutWhitespace(string.Join("\n", lines)))
            return null;
        return new CSharpBlockFormatter.FormattedBody(lines, keep);
    }

    private static string LeadingWhitespace(string value)
    {
        int i = 0;
        while (i < value.Length && (value[i] == ' ' || value[i] == '\t')) i++;
        return value[..i];
    }

    /// <summary>Top-level template spans as <c>[start, end)</c> offsets.</summary>
    private static List<(int Start, int End)>? FindTemplateSpans(string text)
    {
        var spans = new List<(int Start, int End)>();
        int i = 0;
        while (i < text.Length)
        {
            if (SkipNonCode(text, ref i)) continue;

            if (text[i] == '@' && i + 1 < text.Length && text[i + 1] == '<')
            {
                int end = FindTemplateEnd(text, i);
                if (end < 0) return null;
                string span = text[i..end];
                if (span.IndexOf("@<", 2, StringComparison.Ordinal) >= 0) return null;
                spans.Add((i, end));
                i = end;
                continue;
            }

            i++;
        }
        return spans;
    }

    /// <summary>
    /// Skips C# strings, chars, and comments so an <c>@&lt;</c> inside them is
    /// not mistaken for a Razor template start.
    /// </summary>
    private static bool SkipNonCode(string text, ref int i)
    {
        int n = text.Length;
        char c = text[i];

        // Razor comment inside a code block.
        if (c == '@' && i + 1 < n && text[i + 1] == '*')
        {
            int close = text.IndexOf("*@", i + 2, StringComparison.Ordinal);
            i = close < 0 ? n : close + 2;
            return true;
        }
        if (c == '/' && i + 1 < n && text[i + 1] == '/')
        {
            i += 2;
            while (i < n && text[i] != '\n') i++;
            return true;
        }
        if (c == '/' && i + 1 < n && text[i + 1] == '*')
        {
            i += 2;
            while (i + 1 < n && !(text[i] == '*' && text[i + 1] == '/')) i++;
            i = Math.Min(n, i + 2);
            return true;
        }

        // Verbatim strings: @"...", $@"...", @$"...".
        if ((c == '@' && i + 1 < n && text[i + 1] == '"') ||
            (c == '$' && i + 2 < n && text[i + 1] == '@' && text[i + 2] == '"') ||
            (c == '@' && i + 2 < n && text[i + 1] == '$' && text[i + 2] == '"'))
        {
            i += c == '@' && i + 1 < n && text[i + 1] == '"' ? 2 : 3;
            while (i < n)
            {
                if (text[i] == '"')
                {
                    if (i + 1 < n && text[i + 1] == '"') { i += 2; continue; }
                    i++;
                    break;
                }
                i++;
            }
            return true;
        }

        // Raw strings, with optional interpolated prefixes: """...""", $"""...""".
        int quotes = i;
        while (quotes < n && text[quotes] == '$') quotes++;
        if (quotes < n && text[quotes] == '"' && CountRun(text, quotes, '"') >= 3)
        {
            int count = CountRun(text, quotes, '"');
            int close = FindRawClose(text, quotes + count, count);
            i = close < 0 ? n : close + count;
            return true;
        }

        if (c == '$' && i + 1 < n && text[i + 1] == '"')
        {
            i += 2;
            while (i < n)
            {
                if (text[i] == '\\') { i += 2; continue; }
                if (text[i] == '"') { i++; break; }
                i++;
            }
            return true;
        }
        if (c == '"')
        {
            i++;
            while (i < n)
            {
                if (text[i] == '\\') { i += 2; continue; }
                if (text[i] == '"') { i++; break; }
                i++;
            }
            return true;
        }
        if (c == '\'')
        {
            i++;
            while (i < n)
            {
                if (text[i] == '\\') { i += 2; continue; }
                if (text[i] == '\'') { i++; break; }
                i++;
            }
            return true;
        }

        return false;
    }

    /// <summary>End offset of the template starting at the <c>@</c> at <paramref name="start"/>.</summary>
    private static int FindTemplateEnd(string text, int start)
    {
        int open = start + 1;
        if (open + 1 >= text.Length) return -1;
        if (text[open + 1] == '>')
        {
            int emptyClose = text.IndexOf("</>", open + 2, StringComparison.Ordinal);
            return emptyClose < 0 ? -1 : emptyClose + 3;
        }
        if (!IsTagNameStart(text[open + 1])) return -1;

        int nameEnd = open + 2;
        while (nameEnd < text.Length && IsTagNameChar(text[nameEnd])) nameEnd++;
        string name = text[(open + 1)..nameEnd];

        int tagEnd = FindTagEnd(text, open);
        if (tagEnd < 0) return -1;
        if (IsSelfClosing(text, tagEnd)) return tagEnd + 1;

        int depth = 1;
        int i = tagEnd + 1;
        while (i < text.Length)
        {
            if (text[i] == '@' && i + 1 < text.Length && text[i + 1] == '*')
            {
                int close = text.IndexOf("*@", i + 2, StringComparison.Ordinal);
                if (close < 0) return -1;
                i = close + 2;
                continue;
            }
            if (text[i] != '<') { i++; continue; }

            if (MatchesAt(text, i, "<!--"))
            {
                int close = text.IndexOf("-->", i + 4, StringComparison.Ordinal);
                if (close < 0) return -1;
                i = close + 3;
                continue;
            }
            if (MatchesAt(text, i, "<![CDATA["))
            {
                int close = text.IndexOf("]]>", i + 9, StringComparison.Ordinal);
                if (close < 0) return -1;
                i = close + 3;
                continue;
            }

            if (i + 1 < text.Length && text[i + 1] == '/')
            {
                int closeEnd = FindTagEnd(text, i);
                if (closeEnd < 0) return -1;
                if (TagName(text, i + 2).Equals(name, StringComparison.OrdinalIgnoreCase))
                {
                    depth--;
                    if (depth == 0) return closeEnd + 1;
                }
                i = closeEnd + 1;
                continue;
            }

            if (i + 1 < text.Length && IsTagNameStart(text[i + 1]))
            {
                int nestedEnd = FindTagEnd(text, i);
                if (nestedEnd < 0) return -1;
                if (TagName(text, i + 1).Equals(name, StringComparison.OrdinalIgnoreCase) &&
                    !IsSelfClosing(text, nestedEnd))
                    depth++;
                i = nestedEnd + 1;
                continue;
            }

            i++;
        }

        return -1;
    }

    private static int FindTagEnd(string text, int open)
    {
        char quote = '\0';
        for (int i = open + 1; i < text.Length; i++)
        {
            char c = text[i];
            if (quote != '\0')
            {
                if (c == quote) quote = '\0';
                continue;
            }
            if (c is '"' or '\'') { quote = c; continue; }
            if (c == '@' && i + 1 < text.Length && text[i + 1] == '(')
            {
                int close = CSharpBlockFormatter.FindMatchingParen(text, i + 1);
                if (close < 0) return -1;
                i = close;
                continue;
            }
            if (c == '>') return i;
        }
        return -1;
    }

    private static bool IsSelfClosing(string text, int tagEnd)
    {
        int i = tagEnd - 1;
        while (i >= 0 && char.IsWhiteSpace(text[i])) i--;
        return i >= 0 && text[i] == '/';
    }

    private static string TagName(string text, int start)
    {
        int end = start;
        while (end < text.Length && IsTagNameChar(text[end])) end++;
        return text[start..end];
    }

    private static bool IsTagNameStart(char c) => char.IsLetter(c) || c == '_';

    private static bool IsTagNameChar(char c) =>
        char.IsLetterOrDigit(c) || c is '_' or '-' or '.' or ':';

    private static bool MatchesAt(string text, int at, string value) =>
        at + value.Length <= text.Length &&
        text.AsSpan(at, value.Length).SequenceEqual(value);

    private static bool IsCodeDirective(string trimmed) =>
        MatchesKeyword(trimmed, "@code") || MatchesKeyword(trimmed, "@functions");

    // True when the text starts with the keyword and is not followed by an identifier char.
    private static bool MatchesKeyword(string s, string keyword)
    {
        if (!s.StartsWith(keyword, StringComparison.Ordinal)) return false;
        if (s.Length == keyword.Length) return true;
        char after = s[keyword.Length];
        return !(char.IsLetterOrDigit(after) || after == '_');
    }

    private static bool TryFindBrace(string[] lines, int[] starts, int fromLine, out int line, out int col)
    {
        for (int l = fromLine; l < lines.Length; l++)
        {
            int idx = lines[l].IndexOf('{');
            if (idx >= 0) { line = l; col = idx; return true; }
            // Stop scanning if we hit obvious markup before a brace.
            var t = lines[l].TrimStart();
            if (l > fromLine && t.StartsWith('<')) break;
        }
        line = col = -1;
        return false;
    }

    /// <summary>C#-aware scan for the <c>}</c> matching the <c>{</c> at <paramref name="openOffset"/>.</summary>
    private static bool TryFindMatchingBrace(string text, int openOffset, out int closeOffset)
    {
        int depth = 0;
        int i = openOffset;
        int n = text.Length;

        while (i < n)
        {
            char c = text[i];

            // Line comment
            if (c == '/' && i + 1 < n && text[i + 1] == '/')
            {
                i += 2;
                while (i < n && text[i] != '\n') i++;
                continue;
            }
            // Block comment
            if (c == '/' && i + 1 < n && text[i + 1] == '*')
            {
                i += 2;
                while (i + 1 < n && !(text[i] == '*' && text[i + 1] == '/')) i++;
                i = Math.Min(n, i + 2);
                continue;
            }

            // Verbatim string @"..." (and $@"...")
            if ((c == '@' && i + 1 < n && text[i + 1] == '"') ||
                (c == '$' && i + 2 < n && text[i + 1] == '@' && text[i + 2] == '"'))
            {
                i = c == '$' ? i + 2 : i + 1; // now at the quote
                i++; // skip opening quote
                while (i < n)
                {
                    if (text[i] == '"')
                    {
                        if (i + 1 < n && text[i + 1] == '"') { i += 2; continue; }
                        i++;
                        break;
                    }
                    i++;
                }
                continue;
            }

            // Raw string """...""" (3+ quotes)
            if (c == '"' && CountRun(text, i, '"') >= 3)
            {
                int q = CountRun(text, i, '"');
                int close = FindRawClose(text, i + q, q);
                i = close < 0 ? n : close + q;
                continue;
            }

            // Interpolated / regular string "$..."/"..."
            if (c == '"' || (c == '$' && i + 1 < n && text[i + 1] == '"'))
            {
                if (c == '$') i++;
                i++; // skip opening quote
                while (i < n)
                {
                    if (text[i] == '\\') { i += 2; continue; }
                    if (text[i] == '"') { i++; break; }
                    i++;
                }
                continue;
            }

            // Char literal
            if (c == '\'')
            {
                i++;
                while (i < n)
                {
                    if (text[i] == '\\') { i += 2; continue; }
                    if (text[i] == '\'') { i++; break; }
                    i++;
                }
                continue;
            }

            if (c == '{') depth++;
            else if (c == '}')
            {
                depth--;
                if (depth == 0) { closeOffset = i; return true; }
            }
            i++;
        }

        closeOffset = -1;
        return false;
    }

    private static int CountRun(string text, int start, char ch)
    {
        int i = start;
        while (i < text.Length && text[i] == ch) i++;
        return i - start;
    }

    private static int FindRawClose(string text, int from, int quotes)
    {
        int i = from;
        while (i < text.Length)
        {
            if (text[i] == '"' && CountRun(text, i, '"') >= quotes) return i;
            i++;
        }
        return -1;
    }

    /// <summary>
    /// Marks lines whose content sits inside a raw element (pre, textarea, script,
    /// style). Whitespace there is significant, so no code block may be discovered
    /// inside it.
    /// </summary>
    internal static bool[] FindRawLines(string[] lines)
    {
        var raw = new bool[lines.Length];
        string? open = null;
        for (int i = 0; i < lines.Length; i++)
        {
            if (open is not null)
            {
                raw[i] = true;
                if (lines[i].Contains("</" + open, StringComparison.OrdinalIgnoreCase)) open = null;
                continue;
            }

            foreach (var name in RazorFormatter.RawElements)
            {
                int at = lines[i].IndexOf("<" + name, StringComparison.OrdinalIgnoreCase);
                if (at < 0) continue;
                int after = at + name.Length + 1;
                if (after < lines[i].Length &&
                    (char.IsLetterOrDigit(lines[i][after]) || lines[i][after] == '-'))
                    continue;
                if (lines[i].IndexOf("</" + name, at, StringComparison.OrdinalIgnoreCase) >= 0) break;
                raw[i] = true;
                open = name;
                break;
            }
        }
        return raw;
    }

    internal static int[] LineStarts(string[] lines)
    {
        var starts = new int[lines.Length];
        int offset = 0;
        for (int i = 0; i < lines.Length; i++)
        {
            starts[i] = offset;
            offset += lines[i].Length + 1; // +1 for the '\n' used when joining
        }
        return starts;
    }

    internal static int LineOfOffset(int[] starts, int offset)
    {
        int lo = 0, hi = starts.Length - 1;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            if (starts[mid] <= offset) lo = mid; else hi = mid - 1;
        }
        return lo;
    }
}
