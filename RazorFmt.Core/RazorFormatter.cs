using RazorFmt.Core.Formatting;

namespace RazorFmt.Core;

/// <summary>
/// Hybrid Razor formatter. Markup and Razor structure are re-indented by an
/// in-house scanner with a markup tag stack; the C# inside
/// <c>@code</c>/<c>@functions</c> blocks and common control-flow headers is
/// formatted by Roslyn. The structural check rejects detected malformed markup
/// and unsupported inline code-block shapes before emitting changes.
/// </summary>
public sealed class RazorFormatter : IRazorFormatter
{
    private readonly CSharpBlockFormatter _csharp = new();

    /// <summary>
    /// Multiline headers are joined only when the formatted result stays short;
    /// longer ones keep their line breaks so callers can still wrap conditions.
    /// </summary>
    private const int MaxJoinedHeaderLength = 100;

    /// <inheritdoc />
    public FormattingResult Format(string source, FormatterOptions? options = null)
    {
        options ??= new FormatterOptions();
        var result = FormatCore(source, options);
        if (!result.Success) return result;

        if (options.SplitTags)
        {
            string split = SplitTagLines(result.FormattedText, options);
            if (split != result.FormattedText)
            {
                var second = FormatCore(split, options with { SplitTags = false });
                if (second.Success) result = second;
            }
        }

        if (options.WrapAttributes)
        {
            string wrapped = WrapAttributeLines(result.FormattedText, options);
            if (wrapped != result.FormattedText)
            {
                var second = FormatCore(wrapped, options with { SplitTags = false, WrapAttributes = false });
                if (second.Success) result = second;
            }
        }

        return result;
    }

    /// <summary>
    /// Formats the markup inside an <c>@code</c> template span. The span is a
    /// standalone markup fragment, so it is formatted as its own document and
    /// re-indented when it is put back into the C# block.
    /// </summary>
    private IReadOnlyList<string>? FormatTemplateMarkup(string markup, FormatterOptions options)
    {
        // Nested templates are rare and would recurse into this same path.
        if (markup.Contains("@<", StringComparison.Ordinal)) return null;

        var result = FormatCore(markup, options with
        {
            SplitTags = false,
            WrapAttributes = false,
            SplitCode = false,
        });
        if (!result.Success) return null;
        var lines = NormalizeNewlines(result.FormattedText).Split('\n').ToList();
        while (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
        return lines;
    }

    private FormattingResult FormatCore(string source, FormatterOptions options)
    {
        var diagnostics = new List<FormatterDiagnostic>();

        try
        {
            var text = NormalizeNewlines(source);
            var lines = text.Split('\n');

            var blocks = options.FormatCSharp
                ? CodeBlocks.Find(lines, _csharp, options, diagnostics, markup => FormatTemplateMarkup(markup, options))
                : new List<CodeBlock>();
            var spans = RazorExpressions.FindMultilineSpans(lines, blocks, diagnostics);
            if (diagnostics.Count == 0)
                StructureCheck.Check(lines, blocks, spans, diagnostics);
            if (diagnostics.Count != 0)
                return new FormattingResult(source, diagnostics, false);
            var blockByOpen = new Dictionary<int, CodeBlock>();
            foreach (var b in blocks) blockByOpen[b.OpenLine] = b;

            var output = Indent(lines, blockByOpen, spans, options);
            TrimTrailingBlanks(output);

            return new FormattingResult(string.Join(options.NewLine, output), diagnostics, true);
        }
        catch (Exception ex)
        {
            diagnostics.Add(new FormatterDiagnostic("RF999", "Formatting failed: " + ex.Message));
            return new FormattingResult(source, diagnostics, false);
        }
    }

    /// <summary>
    /// Breaks lines that contain several tags into one line per tag. Raw
    /// elements, comments, code blocks, and quoted attribute values are left
    /// alone. A line is only touched when it has at least two opening tags, so
    /// empty one-element pairs such as <c>&lt;span&gt;&lt;/span&gt;</c> stay put
    /// and the result is idempotent.
    /// </summary>
    private string SplitTagLines(string text, FormatterOptions options)
    {
        var lines = NormalizeNewlines(text).Split('\n');
        var skip = SkippedLines(lines, options);

        var output = new List<string>(lines.Length + 16);
        for (int i = 0; i < lines.Length; i++)
        {
            if (skip[i])
            {
                output.Add(lines[i]);
                continue;
            }

            var parts = SplitTagLine(lines[i]) ?? SplitRazorLine(lines[i]);
            if (parts is null)
            {
                output.Add(lines[i]);
                continue;
            }

            output.AddRange(parts);
        }

        return string.Join("\n", output);
    }

    /// <summary>
    /// Wraps long single-tag lines so each attribute gets its own line. Short
    /// tags, tags with following content, and anything inside code blocks, raw
    /// elements, comments, or quoted values are left alone.
    /// </summary>
    private string WrapAttributeLines(string text, FormatterOptions options)
    {
        var lines = NormalizeNewlines(text).Split('\n');
        var skip = SkippedLines(lines, options);
        var output = new List<string>(lines.Length + 16);

        for (int i = 0; i < lines.Length; i++)
        {
            if (skip[i] || lines[i].Length <= options.MaxLineLength)
            {
                output.Add(lines[i]);
                continue;
            }

            var parts = WrapAttributeLine(lines[i], options);
            if (parts is null) output.Add(lines[i]);
            else output.AddRange(parts);
        }

        return string.Join("\n", output);
    }

    /// <summary>Lines that must not be changed by the tag post-passes.</summary>
    private bool[] SkippedLines(string[] lines, FormatterOptions options)
    {
        var diagnostics = new List<FormatterDiagnostic>();
        var blocks = CodeBlocks.Find(lines, _csharp, options, diagnostics);
        var raw = CodeBlocks.FindRawLines(lines);
        var comments = RazorExpressions.CommentLines(lines);
        var skip = new bool[lines.Length];
        foreach (var block in blocks)
            for (int i = block.OpenLine; i <= block.CloseLine && i < skip.Length; i++)
                skip[i] = true;
        for (int i = 0; i < skip.Length; i++)
            skip[i] |= raw[i] || comments[i];
        return skip;
    }

    /// <summary>
    /// Splits one markup line at tag boundaries. Returns null when the line is
    /// not a multi-tag markup line, or when splitting would touch a comment,
    /// quoted value, or Razor expression.
    /// </summary>
    private static List<string>? SplitTagLine(string line)
    {
        string trimmed = line.TrimStart();
        if (!trimmed.StartsWith('<') || trimmed.Contains("<!--", StringComparison.Ordinal))
            return null;

        var spans = RazorExpressions.FindSpans(line);
        var cuts = new List<int>();
        int span = 0, openings = 0;
        char quote = '\0';
        bool inTag = false, hasText = false;
        int tagStart = -1, tagNameEnd = -1;
        bool tagClosing = false;

        for (int i = 0; i < line.Length; i++)
        {
            while (span < spans.Count && spans[span].End < i) span++;
            if (span < spans.Count && i >= spans[span].Start && i <= spans[span].End)
            {
                i = spans[span].End;
                continue;
            }

            char c = line[i];
            if (quote != '\0')
            {
                if (c == quote) quote = '\0';
                continue;
            }
            if (!inTag && !char.IsWhiteSpace(c) && c != '<')
                hasText = true;
            if (c is '"' or '\'')
            {
                quote = c;
                continue;
            }

            if (c == '<')
            {
                if (i + 1 < line.Length && line[i + 1] == '!') return null;
                bool closing = i + 1 < line.Length && line[i + 1] == '/';
                bool opening = i + 1 < line.Length && char.IsLetter(line[i + 1]);
                if (!closing && !opening)
                    continue;

                tagStart = i;
                tagClosing = closing;
                tagNameEnd = ReadTagNameEnd(line, tagStart + (tagClosing ? 2 : 1));
                if (opening) openings++;
                inTag = true;
                continue;
            }

            if (c == '>' && inTag)
            {
                inTag = false;
                if (i + 1 < line.Length && line[i + 1] == '<' &&
                    ShouldSplit(line, i, tagStart, tagNameEnd, tagClosing, hasText))
                {
                    cuts.Add(i + 1);
                }
            }
        }

        if (openings < 2 || cuts.Count == 0) return null;

        var parts = new List<string>(cuts.Count + 1);
        int start = 0;
        foreach (int cut in cuts)
        {
            parts.Add(line[start..cut]);
            start = cut;
        }
        parts.Add(line[start..]);
        return parts;
    }

    private static bool ShouldSplit(
        string line,
        int gt,
        int leftStart,
        int leftNameEnd,
        bool leftClosing,
        bool hasText)
    {
        int right = gt + 1;
        bool rightClosing = right + 1 < line.Length && line[right + 1] == '/';
        int rightNameStart = right + (rightClosing ? 2 : 1);
        int rightNameEnd = ReadTagNameEnd(line, rightNameStart);

        string leftName = leftStart >= 0 && leftNameEnd > leftStart
            ? line[leftStart..leftNameEnd].TrimStart('<', '/')
            : "";
        string rightName = rightNameStart < rightNameEnd
            ? line[rightNameStart..rightNameEnd]
            : "";

        // Splitting between two inline elements adds whitespace to the rendered
        // output. Only break where at least one side is block-level or a
        // component.
        bool leftBlock = IsBlockName(leftName);
        bool rightBlock = IsBlockName(rightName);
        if (!leftBlock && !rightBlock) return false;

        // Keep an empty element such as <span></span> on one line.
        if (!leftClosing && rightClosing &&
            leftName.Length > 0 &&
            string.Equals(leftName, rightName, StringComparison.OrdinalIgnoreCase))
            return false;

        // A closing tag stays with preceding inline text unless its parent is
        // block-level, where the newline is harmless.
        if (leftClosing && rightClosing && hasText && !rightBlock) return false;

        return true;
    }

    private static bool IsBlockName(string name)
    {
        if (name.Length == 0) return false;
        if (char.IsUpper(name[0])) return true;

        return name.ToLowerInvariant() is
            "div" or "section" or "article" or "main" or "header" or "footer" or
            "nav" or "aside" or "form" or "fieldset" or "ul" or "ol" or "li" or
            "table" or "thead" or "tbody" or "tfoot" or "tr" or "td" or "th" or
            "p" or "h1" or "h2" or "h3" or "h4" or "h5" or "h6" or
            "blockquote" or "pre" or "figure" or "details" or "dialog" or
            "template" or "body" or "html" or "head";
    }

    /// <summary>
    /// True when a brace is a block boundary rather than literal text. Text
    /// such as <c>&lt;p&gt;{value}&lt;/p&gt;</c> is left alone.
    /// </summary>
    private static bool IsStructuralBrace(string line, int index, char brace)
    {
        int p = index - 1;
        while (p >= 0 && char.IsWhiteSpace(line[p])) p--;
        if (p < 0) return false;

        char previous = line[p];
        if (brace == '}')
            return previous is '>' or '}' or ';' or '{' or ')';

        if (previous == ')') return true;

        int end = p + 1;
        while (p >= 0 && char.IsLetter(line[p])) p--;
        string word = line[(p + 1)..end];
        return word is "else" or "try" or "finally" or "do";
    }

    private static int ReadTagNameEnd(string line, int start)
    {
        int i = start;
        while (i < line.Length && (char.IsLetterOrDigit(line[i]) || line[i] is '.' or '_' or '-' or ':'))
            i++;
        return i;
    }

    /// <summary>Wraps one long tag with two or more attributes onto several lines.</summary>
    private static List<string>? WrapAttributeLine(string line, FormatterOptions options)
    {
        string trimmed = line.TrimStart();
        if (!trimmed.StartsWith('<') ||
            trimmed.StartsWith("</", StringComparison.Ordinal) ||
            trimmed.Contains("<!--", StringComparison.Ordinal))
            return null;

        int indent = line.Length - trimmed.Length;
        int nameStart = indent + 1;
        int nameEnd = ReadTagNameEnd(line, nameStart);
        if (nameEnd <= nameStart) return null;

        int gt = FindTagEnd(line, nameEnd);
        if (gt < 0) return null;

        bool selfClosing = gt > 0 && line[gt - 1] == '/';
        int attributeEnd = selfClosing ? gt - 1 : gt;
        var attributes = SplitAttributes(line[nameEnd..attributeEnd]);
        if (attributes is null || attributes.Count < 2) return null;

        string unit = options.UseTabs ? "\t" : new string(' ', Math.Max(1, options.IndentSize));
        string prefix = line[..indent];
        string name = line[indent..nameEnd];
        var parts = new List<string>(attributes.Count + 1)
        {
            $"{prefix}{name} {attributes[0]}"
        };

        for (int i = 1; i < attributes.Count - 1; i++)
            parts.Add($"{prefix}{unit}{attributes[i]}");

        string suffix = line[(gt + 1)..];
        string end = selfClosing ? " />" : ">";
        parts.Add($"{prefix}{unit}{attributes[^1]}{end}{suffix}");
        return parts;
    }

    /// <summary>Splits the attribute text of a tag on whitespace outside quotes and expressions.</summary>
    private static List<string>? SplitAttributes(string text)
    {
        string value = text.Trim();
        if (value.Length == 0) return null;

        var spans = RazorExpressions.FindSpans(value);
        var result = new List<string>();
        int span = 0, start = 0;
        char quote = '\0';

        for (int i = 0; i < value.Length; i++)
        {
            while (span < spans.Count && spans[span].End < i) span++;
            if (span < spans.Count && i >= spans[span].Start && i <= spans[span].End)
            {
                i = spans[span].End;
                continue;
            }

            char c = value[i];
            if (quote != '\0')
            {
                if (c == quote) quote = '\0';
                continue;
            }
            if (c is '"' or '\'')
            {
                quote = c;
                continue;
            }
            if (char.IsWhiteSpace(c))
            {
                if (i > start)
                {
                    string attribute = value[start..i].Trim();
                    if (attribute.Length > 0) result.Add(attribute);
                }
                start = i + 1;
            }
        }

        string tail = value[start..].Trim();
        if (tail.Length > 0) result.Add(tail);
        return result.Count > 0 ? result : null;
    }

    /// <summary>
    /// Splits an inline Razor block such as <c>@if (x) {&lt;div&gt;...}</c> into
    /// one line per header, brace, and tag. Only lines that start with a Razor
    /// block keyword and contain markup are considered.
    /// </summary>
    private static List<string>? SplitRazorLine(string line)
    {
        string trimmed = line.TrimStart();
        if (!RazorHeaders.StartsBlock(trimmed) || !line.Contains('<')) return null;

        var spans = RazorExpressions.FindSpans(line);
        int span = 0;
        int leading = line.Length - trimmed.Length;
        int headerOpen = -1, headerClose = -1;
        if (RazorHeaders.TryFindStart(trimmed, out _, out int open))
        {
            headerOpen = leading + open;
            headerClose = CSharpBlockFormatter.FindMatchingParen(line, headerOpen);
        }

        var cuts = new List<int>();
        char quote = '\0';
        bool inTag = false;
        for (int i = 0; i < line.Length; i++)
        {
            if (headerOpen >= 0 && i >= headerOpen && i <= headerClose)
            {
                i = headerClose;
                continue;
            }

            while (span < spans.Count && spans[span].End < i) span++;
            if (span < spans.Count && i >= spans[span].Start && i <= spans[span].End)
            {
                i = spans[span].End;
                continue;
            }

            char c = line[i];
            if (quote != '\0')
            {
                if (c == quote) quote = '\0';
                continue;
            }
            if (c is '"' or '\'')
            {
                quote = c;
                continue;
            }

            if (c == '<')
            {
                inTag = true;
                continue;
            }
            if (c == '>' && inTag)
            {
                inTag = false;
                if (i + 1 < line.Length && line[i + 1] == '<') cuts.Add(i + 1);
                continue;
            }
            if (!inTag && (c == '{' || c == '}') && IsStructuralBrace(line, i, c))
            {
                cuts.Add(i);
                cuts.Add(i + 1);
            }
        }

        cuts.Sort();
        var parts = new List<string>();
        int start = 0;
        foreach (int cut in cuts.Distinct())
        {
            if (cut <= start || cut >= line.Length) continue;
            string part = line[start..cut].Trim();
            if (part.Length > 0) parts.Add(part);
            start = cut;
        }
        string tail = line[start..].Trim();
        if (tail.Length > 0) parts.Add(tail);

        return parts.Count > 1 ? parts : null;
    }

    private static string NormalizeNewlines(string s) => s.Replace("\r\n", "\n").Replace("\r", "\n");

    private static void TrimTrailingBlanks(List<string> output)
    {
        while (output.Count > 0 && output[^1].Length == 0) output.RemoveAt(output.Count - 1);
        output.Add(""); // results in exactly one trailing newline after the join
    }

    private List<string> Indent(
        string[] lines,
        Dictionary<int, CodeBlock> blocks,
        IReadOnlyList<RazorExpressions.ExpressionSpan> spans,
        FormatterOptions options)
    {
        var padUnit = options.UseTabs ? "\t" : new string(' ', Math.Max(1, options.IndentSize));
        var output = new List<string>(lines.Length);
        var lineSpans = RazorExpressions.MapToLines(lines.Length, spans);
        var tags = new List<TagFrame>();
        PendingTag? pendingTag = null;
        int braceDepth = 0, caseDepth = 0;
        bool inRazorComment = false, inHtmlComment = false;
        string? raw = null;
        bool pendingSwitch = false;
        var switches = new Stack<SwitchBlock>();
        int i = 0;

        int Depth() => tags.Count + braceDepth + caseDepth;

        while (i < lines.Length)
        {
            // @code / @functions block: emit opener + Roslyn body + closing brace.
            if (blocks.TryGetValue(i, out var block))
            {
                pendingSwitch = false;
                if (block.Preserve)
                {
                    for (int l = i; l <= block.CloseLine; l++) output.Add(lines[l]);
                    i = block.CloseLine + 1;
                    continue;
                }
                int depth = Depth();
                for (int l = i; l < block.BraceLine; l++)
                    output.Add(Pad(padUnit, depth) + lines[l].Trim());
                output.Add(Pad(padUnit, depth) + block.OpenText);
                for (int b = 0; b < block.Body.Count; b++)
                {
                    string bodyLine = block.Body[b];
                    if (bodyLine.Length == 0) { output.Add(""); continue; }
                    bool keep = b < block.KeepIndent.Count && block.KeepIndent[b];
                    output.Add((keep ? "" : Pad(padUnit, depth + 1)) + bodyLine);
                }
                output.Add(Pad(padUnit, depth) + "}");
                i = block.CloseLine + 1;
                continue;
            }

            var trimmed = lines[i].Trim();

            // Raw / preformatted elements: content whitespace is significant, so emit verbatim.
            if (raw is not null)
            {
                output.Add(lines[i]);
                int close = trimmed.IndexOf("</" + raw, StringComparison.OrdinalIgnoreCase);
                if (close >= 0)
                {
                    raw = null;
                    // Tags after the raw close on the same line still affect nesting.
                    int gt = FindTagEnd(trimmed, close);
                    if (gt >= 0) ApplyTags(TagEvents(trimmed[(gt + 1)..]), tags, ref raw);
                }
                i++;
                continue;
            }

            // A tag opened on an earlier line is still collecting attributes.
            // The open frame is already on the stack so continuation lines align
            // one level under the tag. Pop it again if the tag closes itself.
            if (pendingTag is not null)
            {
                string continuation = RazorExpressions.Format(trimmed, _csharp, options);
                output.Add(continuation.Length == 0 ? "" : Pad(padUnit, Depth()) + continuation);
                char quote = pendingTag.Quote;
                int gt = FindTagEnd(continuation, 0, ref quote);
                if (gt >= 0)
                {
                    bool selfClose = gt > 0 && continuation[gt - 1] == '/';
                    bool rawStarted = false;
                    if (pendingTag.Frame is not null)
                    {
                        if (selfClose || VoidElements.Contains(pendingTag.Name))
                        {
                            tags.Remove(pendingTag.Frame);
                        }
                        else if (IsRawElement(pendingTag.Name))
                        {
                            // Raw elements do not stay on the tag stack; their
                            // content is emitted verbatim until the close tag.
                            tags.Remove(pendingTag.Frame);
                            if (!ContainsCloseTag(continuation[(gt + 1)..], pendingTag.Name))
                            {
                                raw = pendingTag.Name.ToLowerInvariant();
                                rawStarted = true;
                            }
                        }
                    }
                    pendingTag = null;

                    // Content after the tag's '>' can still open or close tags.
                    if (!rawStarted) ApplyTags(TagEvents(continuation[(gt + 1)..]), tags, ref raw);
                }
                else
                {
                    pendingTag = pendingTag with { Quote = quote };
                }
                i++;
                continue;
            }

            // Comments (Razor and HTML), may span lines.
            if (inRazorComment)
            {
                output.Add(Pad(padUnit, Depth()) + trimmed);
                if (trimmed.Contains("*@")) inRazorComment = false;
                i++;
                continue;
            }
            if (trimmed.StartsWith("@*", StringComparison.Ordinal))
            {
                output.Add(Pad(padUnit, Depth()) + trimmed);
                if (!trimmed.Contains("*@")) inRazorComment = true;
                i++;
                continue;
            }
            if (inHtmlComment)
            {
                output.Add(Pad(padUnit, Depth()) + trimmed);
                if (trimmed.Contains("-->")) inHtmlComment = false;
                i++;
                continue;
            }
            if (trimmed.StartsWith("<!--", StringComparison.Ordinal))
            {
                output.Add(Pad(padUnit, Depth()) + trimmed);
                if (!trimmed.Contains("-->")) inHtmlComment = true;
                i++;
                continue;
            }

            // A multiline @( ... ) expression is C# the line scanner cannot
            // interpret. Emit the line that opens it, keep the expression lines
            // as written (shifted with the opening line), then resume markup.
            var expression = lineSpans[i];
            if (expression is not null && i == expression.StartLine)
            {
                int expressionDepth = Depth();
                string original = lines[i];
                string newIndent = Pad(padUnit, expressionDepth);
                output.Add(newIndent + trimmed);

                // Markup before '@(' still opens or closes tags.
                string prefix = original[..Math.Min(expression.StartColumn, original.Length)];
                ApplyTags(TagEvents(prefix), tags, ref raw);

                string originalIndent = LeadingWhitespace(original);
                for (int l = i + 1; l <= expression.EndLine; l++)
                {
                    string line = lines[l];
                    output.Add(line.Length == 0
                        ? ""
                        : line.StartsWith(originalIndent, StringComparison.Ordinal)
                            ? newIndent + line[originalIndent.Length..]
                            : line);
                }

                // Markup after the closing ')' still affects nesting.
                string endLine = lines[expression.EndLine];
                string suffix = endLine[Math.Min(expression.EndColumn + 1, endLine.Length)..];
                ApplyTags(TagEvents(suffix), tags, ref raw);

                i = expression.EndLine + 1;
                continue;
            }

            // Blank lines.
            if (trimmed.Length == 0)
            {
                if (!options.NormalizeBlankLines) output.Add("");
                else if (output.Count > 0 && output[^1].Length != 0) output.Add("");
                i++;
                continue;
            }

            // Razor explicit text: everything after '@:' is literal output, so
            // '<' and '}' on the line must not change the structure.
            if (trimmed.StartsWith("@:", StringComparison.Ordinal))
            {
                output.Add(Pad(padUnit, Depth()) + trimmed);
                i++;
                continue;
            }

            // A control-flow header whose '(...)' spans lines. Join it when the
            // formatted result stays readable; otherwise keep the line breaks and
            // indent the continuation lines one level deeper.
            if (RazorHeaders.TryFindStart(trimmed, out _, out int headerOpen) &&
                CSharpBlockFormatter.FindMatchingParen(trimmed, headerOpen) < 0)
            {
                int end = RazorHeaders.FindSpanEnd(lines, i, headerOpen, out string joined);
                if (end > i)
                {
                    string? single = RazorHeaders.CanJoinLines(joined)
                        ? RazorHeaders.Format(RazorHeaders.Collapse(joined), _csharp, options)
                        : null;

                    if (single is not null && single.Length <= MaxJoinedHeaderLength)
                    {
                        trimmed = single;
                        i = end; // the continuation lines are consumed
                    }
                    else
                    {
                        if (trimmed[0] == '}') braceDepth = Math.Max(0, braceDepth - 1);
                        int headerDepth = Depth();
                        output.Add(Pad(padUnit, headerDepth) + trimmed);
                        for (int line = i + 1; line <= end; line++)
                        {
                            string continuation = lines[line].Trim();
                            output.Add(continuation.Length == 0 ? "" : Pad(padUnit, headerDepth + 1) + continuation);
                        }

                        bool opensBrace = lines[end].TrimEnd().EndsWith('{');
                        if (opensBrace)
                        {
                            braceDepth++;
                            if (IsSwitchDirective(trimmed)) switches.Push(new SwitchBlock(Depth()));
                        }
                        pendingSwitch = !opensBrace && IsSwitchDirective(trimmed);
                        i = end + 1;
                        continue;
                    }
                }
            }

            // Case labels align with the switch body; statements/markup inside a
            // case get one extra level until the next label or the switch closes.
            if (switches.TryPeek(out var current) &&
                Depth() == current.BodyDepth + (current.InCase ? 1 : 0))
            {
                if (StructureCheck.IsClosingBraceLine(trimmed))
                {
                    if (current.InCase) caseDepth--;
                    switches.Pop();
                }
                else if (IsCaseLabel(trimmed))
                {
                    if (current.InCase) caseDepth--;
                    output.Add(Pad(padUnit, Depth()) + trimmed);
                    caseDepth++;
                    current.InCase = true;
                    i++;
                    continue;
                }
            }

            // Format the C# condition inside @if/@foreach/@for/etc. with Roslyn.
            // The Razor keyword, braces and trailing content stay untouched.
            string display = RazorHeaders.Format(trimmed, _csharp, options) ?? trimmed;
            display = RazorDirectives.Format(display, _csharp, options) ?? display;

            // Explicit @( ... ) expressions in text and attributes are C# too.
            // Header lines are skipped: the expression may contain "@(" in a
            // string, and the header itself is already formatted.
            if (!RazorHeaders.TryFindStart(display, out _, out _))
                display = RazorExpressions.Format(display, _csharp, options);

            // A leading '}' closes a Razor block before this line is indented.
            if (display[0] == '}') braceDepth = Math.Max(0, braceDepth - 1);
            int lineDepth = Depth();

            // The C# in a control-flow header is not markup: '<' inside a
            // string must not open a tag or a raw element.
            string tagSource = display;
            if (RazorHeaders.TryFindStart(display, out _, out int tagHeaderOpen))
            {
                int headerClose = CSharpBlockFormatter.FindMatchingParen(display, tagHeaderOpen);
                tagSource = headerClose >= 0
                    ? display[..tagHeaderOpen] + new string(' ', headerClose + 1 - tagHeaderOpen) + display[(headerClose + 1)..]
                    : display[..tagHeaderOpen];
            }

            // Apply markup tag events in order. The line is emitted at the depth
            // after leading closes but before its first opening tag.
            bool opened = false;
            foreach (var tag in TagEvents(tagSource))
            {
                if (tag.Closing)
                {
                    PopTo(tags, tag.Name);
                    if (!opened) lineDepth = Depth();
                    if (tag.Incomplete)
                    {
                        pendingTag = new PendingTag(tag.Name, Frame: null, tag.Quote);
                        break;
                    }
                    continue;
                }

                AutoCloseParagraph(tags, tag.Name);
                AutoCloseOptional(tags, tag.Name);
                if (!opened) { lineDepth = Depth(); opened = true; }

                if (tag.Incomplete)
                {
                    // Indent continuation lines until the tag's '>' is found.
                    // The frame is removed then for void or self-closing tags.
                    var pendingFrame = new TagFrame(tag.Name, IsOptional(tag.Name));
                    tags.Add(pendingFrame);
                    pendingTag = new PendingTag(tag.Name, pendingFrame, tag.Quote);
                    break;
                }

                if (!tag.SelfClosing && IsRawElement(tag.Name) &&
                    !ContainsCloseTag(display, tag.Name))
                {
                    raw = tag.Name.ToLowerInvariant();
                    break;
                }

                if (!tag.SelfClosing && !VoidElements.Contains(tag.Name))
                    tags.Add(new TagFrame(tag.Name, IsOptional(tag.Name)));
            }

            output.Add(Pad(padUnit, lineDepth) + display);
            if (display.EndsWith("{", StringComparison.Ordinal)) braceDepth++;

            if ((display == "{" && pendingSwitch) ||
                (IsSwitchDirective(display) && display.EndsWith('{')))
            {
                switches.Push(new SwitchBlock(Depth()));
                pendingSwitch = false;
            }
            else if (IsSwitchDirective(display)) pendingSwitch = true;
            else pendingSwitch = false;
            i++;
        }

        return output;
    }

    private static string Pad(string unit, int depth) => depth <= 0 ? "" : string.Concat(Enumerable.Repeat(unit, depth));

    private static string LeadingWhitespace(string line)
    {
        int n = 0;
        while (n < line.Length && line[n] is ' ' or '\t') n++;
        return line[..n];
    }

    private sealed class SwitchBlock(int bodyDepth)
    {
        public int BodyDepth { get; } = bodyDepth;
        public bool InCase { get; set; }
    }

    private static bool IsSwitchDirective(string line) =>
        line.StartsWith("@switch", StringComparison.Ordinal) &&
        (line.Length == 7 || !char.IsLetterOrDigit(line[7]) && line[7] != '_');

    private static bool IsCaseLabel(string line)
    {
        if (line.StartsWith("case ", StringComparison.Ordinal)) return line.Contains(':');
        if (!line.StartsWith("default", StringComparison.Ordinal)) return false;
        int at = "default".Length;
        while (at < line.Length && char.IsWhiteSpace(line[at])) at++;
        return at < line.Length && line[at] == ':';
    }

    private static bool ContainsCloseTag(string line, string tag) =>
        line.Contains("</" + tag, StringComparison.OrdinalIgnoreCase);

    internal static readonly HashSet<string> RawElements = new(StringComparer.OrdinalIgnoreCase)
    {
        "pre", "textarea", "script", "style",
    };

    private static bool IsRawElement(string name) => RawElements.Contains(name);

    /// <summary>
    /// HTML void elements. SVG and MathML have no void elements: a tag such as
    /// <c>&lt;circle/&gt;</c> is closed by its <c>/&gt;</c>, and
    /// <c>&lt;defs&gt;...&lt;/defs&gt;</c> nests like any other element.
    /// </summary>
    internal static readonly HashSet<string> VoidElements = new(StringComparer.OrdinalIgnoreCase)
    {
        "area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta",
        "param", "source", "track", "wbr",
    };

    /// <summary>Lists the markup tags on one line, ignoring C# generics/comments/expressions.</summary>
    private static List<TagEvent> TagEvents(string s)
    {
        var events = new List<TagEvent>();
        var expressions = RazorExpressions.FindSpans(s);
        int span = 0;
        int i = 0;
        while (i < s.Length)
        {
            if (s[i] != '<') { i++; continue; }

            int lt = i;

            // '<' inside a Razor expression is C#, not markup.
            while (span < expressions.Count && expressions[span].End < lt) span++;
            if (span < expressions.Count && lt > expressions[span].Start)
            {
                i = expressions[span].End + 1;
                continue;
            }

            char prev = lt > 0 ? s[lt - 1] : '\0';
            char next = lt + 1 < s.Length ? s[lt + 1] : '\0';
            bool close = next == '/';

            if (next is '!' or '?') { i = SkipToGt(s, lt); continue; }

            int nameStart2 = close ? lt + 2 : lt + 1;
            string name = ReadName(s, nameStart2);
            if (name.Length == 0) { i = lt + 1; continue; }
            if (!LooksLikeMarkup(name)) { i = lt + 1; continue; }

            // A '<' glued to text is a C# generic (List<Item>) unless the same
            // line also closes it (hello<span>x</span>). "@<tag>" is a Razor
            // template start.
            bool nameStart = close || lt == 0 || char.IsWhiteSpace(prev) || prev is '>' or '"' or '\'' or '=' or '@';
            if (!nameStart &&
                s.IndexOf("</" + name, nameStart2 + name.Length, StringComparison.OrdinalIgnoreCase) < 0)
            {
                i = lt + 1;
                continue;
            }

            char quote = '\0';
            int gt = FindTagEnd(s, nameStart2 + name.Length, ref quote);
            if (gt < 0)
            {
                // The tag continues on the next line; everything after it belongs to the tag.
                events.Add(new TagEvent(name, close, SelfClosing: false, Incomplete: true, quote));
                break;
            }

            events.Add(new TagEvent(name, close, gt > 0 && s[gt - 1] == '/', Incomplete: false));
            i = gt + 1;
        }
        return events;
    }

    private static void PopTo(List<TagFrame> tags, string name)
    {
        for (int i = tags.Count - 1; i >= 0; i--)
        {
            if (!string.Equals(tags[i].Name, name, StringComparison.OrdinalIgnoreCase)) continue;
            tags.RemoveRange(i, tags.Count - i);
            return;
        }
    }

    private static void AutoCloseOptional(List<TagFrame> tags, string name)
    {
        string? group = OptionalGroup(name);
        if (group is null) return;
        while (tags.Count > 0 && tags[^1].Optional && OptionalGroup(tags[^1].Name) == group)
            tags.RemoveAt(tags.Count - 1);
    }

    /// <summary>Updates tag nesting without emitting anything (used after a raw close tag).</summary>
    private static void ApplyTags(List<TagEvent> events, List<TagFrame> tags, ref string? raw)
    {
        for (int i = 0; i < events.Count; i++)
        {
            var tag = events[i];
            if (tag.Closing)
            {
                PopTo(tags, tag.Name);
                continue;
            }

            AutoCloseParagraph(tags, tag.Name);
            AutoCloseOptional(tags, tag.Name);
            if (tag.Incomplete) break;

            if (!tag.SelfClosing && IsRawElement(tag.Name))
            {
                bool closedOnLine = events.Skip(i + 1).Any(e =>
                    e.Closing && string.Equals(e.Name, tag.Name, StringComparison.OrdinalIgnoreCase));
                if (!closedOnLine)
                {
                    raw = tag.Name.ToLowerInvariant();
                    return;
                }
                continue;
            }

            if (!tag.SelfClosing && !VoidElements.Contains(tag.Name))
                tags.Add(new TagFrame(tag.Name, IsOptional(tag.Name)));
        }
    }

    /// <summary>HTML closes an open &lt;p&gt; when block-level content starts.</summary>
    private static void AutoCloseParagraph(List<TagFrame> tags, string name)
    {
        if (tags.Count > 0 && tags[^1].Optional &&
            tags[^1].Name.Equals("p", StringComparison.OrdinalIgnoreCase) &&
            BlockElements.Contains(name))
            tags.RemoveAt(tags.Count - 1);
    }

    private static bool IsOptional(string name) => OptionalGroup(name) is not null;

    private static readonly HashSet<string> BlockElements = new(StringComparer.OrdinalIgnoreCase)
    {
        "address", "article", "aside", "blockquote", "caption", "colgroup", "dd", "details",
        "dialog", "div", "dl", "dt", "fieldset", "figcaption", "figure", "footer", "form",
        "h1", "h2", "h3", "h4", "h5", "h6", "header", "hgroup", "hr", "li", "main", "menu",
        "nav", "ol", "p", "pre", "search", "section", "summary", "table", "tbody", "td",
        "tfoot", "th", "thead", "tr", "ul",
    };

    private static string? OptionalGroup(string name) => name.ToLowerInvariant() switch
    {
        "li" => "li",
        "p" => "p",
        "dt" or "dd" => "definition",
        "option" => "option",
        "optgroup" => "optgroup",
        "tr" => "tr",
        "td" or "th" => "cell",
        "thead" or "tbody" or "tfoot" => "rowgroup",
        "colgroup" => "colgroup",
        "rt" or "rp" => "ruby",
        _ => null,
    };

    private sealed class TagFrame(string name, bool optional)
    {
        public string Name { get; } = name;
        public bool Optional { get; } = optional;
    }

    private sealed record PendingTag(string Name, TagFrame? Frame, char Quote);

    private sealed record TagEvent(string Name, bool Closing, bool SelfClosing, bool Incomplete, char Quote = '\0');

    private static int SkipToGt(string s, int from)
    {
        int gt = s.IndexOf('>', from);
        return gt < 0 ? s.Length : gt + 1;
    }

    private static string ReadName(string s, int start)
    {
        int j = start;
        while (j < s.Length)
        {
            char c = s[j];
            if (char.IsLetterOrDigit(c) || c is '.' or '_' or ':' or '-') j++;
            else break;
        }
        return s[start..j];
    }

    private static bool LooksLikeMarkup(string name)
    {
        if (name.Length == 0) return false;
        if (char.IsUpper(name[0])) return true;               // component / SVG-cased
        if (name.IndexOfAny(new[] { '-', ':', '.' }) >= 0) return true;
        if (KnownHtml.Contains(name) || KnownSvgAndMathMl.Contains(name)) return true;

        // SVG filter primitives: feGaussianBlur, feOffset, feMerge, ...
        return name.Length > 2 && name.StartsWith("fe", StringComparison.Ordinal) && char.IsUpper(name[2]);
    }

    private static readonly HashSet<string> KnownSvgAndMathMl = new(StringComparer.OrdinalIgnoreCase)
    {
        // SVG
        "g", "path", "rect", "circle", "ellipse", "line", "polyline", "polygon",
        "defs", "use", "symbol", "clipPath", "mask", "pattern", "marker", "image",
        "linearGradient", "radialGradient", "stop", "filter", "tspan", "textPath",
        "foreignObject", "desc", "metadata", "view", "animate", "animateMotion",
        "animateTransform", "set", "mpath",
        // MathML
        "mi", "mn", "mo", "ms", "mtext", "mrow", "mfrac", "msqrt", "mroot", "msub",
        "msup", "msubsup", "munder", "mover", "munderover", "mtable", "mtr", "mtd",
        "mspace", "mstyle", "mpadded", "mphantom", "menclose", "semantics",
        "annotation", "annotation-xml",
    };

    private static readonly HashSet<string> KnownHtml = new(StringComparer.OrdinalIgnoreCase)
    {
        "html", "head", "body", "title", "meta", "link", "style", "script", "noscript",
        "base", "header", "nav", "main", "section", "article", "aside", "footer",
        "address", "hgroup", "search", "h1", "h2", "h3", "h4", "h5", "h6", "p", "div",
        "blockquote", "pre", "hr", "ol", "ul", "li", "dl", "dt", "dd", "figure",
        "figcaption", "menu", "a", "span", "br", "wbr", "em", "strong", "b", "i", "u",
        "small", "mark", "cite", "q", "code", "kbd", "samp", "var", "sub", "sup", "time",
        "data", "abbr", "dfn", "bdi", "bdo", "ruby", "rt", "rp", "s", "del", "ins",
        "img", "picture", "source", "audio", "video", "track", "iframe", "embed",
        "object", "param", "map", "area", "canvas", "svg", "math", "table", "caption",
        "colgroup", "col", "thead", "tbody", "tfoot", "tr", "th", "td", "form",
        "fieldset", "legend", "label", "input", "button", "select", "datalist",
        "optgroup", "option", "textarea", "output", "progress", "meter", "details",
        "summary", "dialog", "template", "slot", "text",
    };

    private static int FindTagEnd(string s, int from) => FindTagEnd(s, from, '\0');

    private static int FindTagEnd(string s, int from, char quote)
    {
        var expressions = RazorExpressions.FindSpans(s);
        return FindTagEnd(s, from, ref quote, expressions);
    }

    /// <summary>
    /// Finds the tag's closing <c>&gt;</c>, carrying quote state across lines.
    /// Returns -1 when the tag is still open and updates <paramref name="quote"/>.
    /// </summary>
    private static int FindTagEnd(string s, int from, ref char quote)
    {
        var expressions = RazorExpressions.FindSpans(s);
        return FindTagEnd(s, from, ref quote, expressions);
    }

    private static int FindTagEnd(
        string s,
        int from,
        ref char quote,
        IReadOnlyList<(int Start, int End)> expressions)
    {
        int span = 0;
        for (int j = from; j < s.Length; j++)
        {
            // C# inside a Razor expression is opaque: its quotes and '>' do
            // not affect the tag.
            while (span < expressions.Count && expressions[span].End < j) span++;
            if (span < expressions.Count && j >= expressions[span].Start && j <= expressions[span].End)
            {
                j = expressions[span].End;
                continue;
            }

            char c = s[j];
            if (quote != '\0') { if (c == quote) quote = '\0'; continue; }
            if (c is '"' or '\'') { quote = c; continue; }
            if (c == '>') return j;
        }
        return -1;
    }
}
