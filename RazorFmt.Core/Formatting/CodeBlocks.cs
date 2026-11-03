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
        List<FormatterDiagnostic> diagnostics)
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

            // @code bodies may contain Razor templates (@<div> ... </div>),
            // which are not C#. Roslyn cannot format those; keep the directive
            // block as written. A mixed @{ ... } block falls through to the
            // normal line indenter, which can still indent its markup.
            if (isDirective && bodyText.Contains("@<", StringComparison.Ordinal))
            {
                result.Add(new CodeBlock(
                    i, braceLine, closeLine,
                    Array.Empty<string>(), Array.Empty<bool>(), "", Preserve: true));
                i = closeLine;
                continue;
            }

            CSharpBlockFormatter.FormattedBody? body;
            try
            {
                if (isRazorBlock)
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
