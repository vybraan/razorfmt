using RazorFmt.Core.Formatting;

namespace RazorFmt.Core;

/// <summary>
/// Hybrid Razor formatter. Markup and Razor structure are re-indented by an
/// in-house scanner; the C# inside <c>@code</c>/<c>@functions</c> blocks is
/// formatted by Roslyn. The structural check rejects detected malformed
/// markup and unsupported inline code-block shapes before emitting changes.
/// </summary>
public sealed class RazorFormatter : IRazorFormatter
{
    private readonly CSharpBlockFormatter _csharp = new();

    /// <inheritdoc />
    public FormattingResult Format(string source, FormatterOptions? options = null)
    {
        options ??= new FormatterOptions();
        var diagnostics = new List<FormatterDiagnostic>();

        try
        {
            var text = NormalizeNewlines(source);
            var lines = text.Split('\n');

            var blocks = options.FormatCSharp
                ? CodeBlocks.Find(lines, _csharp, options, diagnostics)
                : new List<CodeBlock>();
            if (diagnostics.Count == 0)
                StructureCheck.Check(lines, blocks, diagnostics);
            if (diagnostics.Count != 0)
                return new FormattingResult(source, diagnostics, false);
            var blockByOpen = new Dictionary<int, CodeBlock>();
            foreach (var b in blocks) blockByOpen[b.OpenLine] = b;

            var output = Indent(lines, blockByOpen, options);
            TrimTrailingBlanks(output);

            return new FormattingResult(string.Join(options.NewLine, output), diagnostics, true);
        }
        catch (Exception ex)
        {
            diagnostics.Add(new FormatterDiagnostic("RF999", "Formatting failed: " + ex.Message));
            return new FormattingResult(source, diagnostics, false);
        }
    }

    private static string NormalizeNewlines(string s) => s.Replace("\r\n", "\n").Replace("\r", "\n");

    private static void TrimTrailingBlanks(List<string> output)
    {
        while (output.Count > 0 && output[^1].Length == 0) output.RemoveAt(output.Count - 1);
        output.Add(""); // results in exactly one trailing newline after the join
    }

    private static List<string> Indent(
        string[] lines,
        Dictionary<int, CodeBlock> blocks,
        FormatterOptions options)
    {
        var padUnit = options.UseTabs ? "\t" : new string(' ', Math.Max(1, options.IndentSize));
        var output = new List<string>(lines.Length);
        int depth = 0;
        bool inRazorComment = false, inHtmlComment = false;
        string? raw = null;
        bool pendingSwitch = false;
        var switches = new Stack<SwitchBlock>();
        int i = 0;

        while (i < lines.Length)
        {
            // @code / @functions block: emit opener + Roslyn body + closing brace.
            if (blocks.TryGetValue(i, out var block))
            {
                pendingSwitch = false;
                for (int l = i; l <= block.BraceLine; l++)
                    output.Add(Pad(padUnit, depth) + lines[l].Trim());
                foreach (var bodyLine in block.Body)
                    output.Add(bodyLine.Length == 0 ? "" : Pad(padUnit, depth + 1) + bodyLine);
                output.Add(Pad(padUnit, depth) + "}");
                i = block.CloseLine + 1;
                continue;
            }

            var trimmed = lines[i].Trim();

            // Raw / preformatted elements: content whitespace is significant, so emit verbatim.
            if (raw is not null)
            {
                output.Add(lines[i]);
                if (ContainsCloseTag(trimmed, raw)) raw = null;
                i++;
                continue;
            }
            if (StartsRawElement(trimmed, out var rawName))
            {
                output.Add(Pad(padUnit, depth) + trimmed);
                if (!ContainsCloseTag(trimmed, rawName)) raw = rawName;
                i++;
                continue;
            }

            // Comments (Razor and HTML), may span lines.
            if (inRazorComment)
            {
                output.Add(Pad(padUnit, depth) + trimmed);
                if (trimmed.Contains("*@")) inRazorComment = false;
                i++;
                continue;
            }
            if (trimmed.StartsWith("@*", StringComparison.Ordinal))
            {
                output.Add(Pad(padUnit, depth) + trimmed);
                if (!trimmed.Contains("*@")) inRazorComment = true;
                i++;
                continue;
            }
            if (inHtmlComment)
            {
                output.Add(Pad(padUnit, depth) + trimmed);
                if (trimmed.Contains("-->")) inHtmlComment = false;
                i++;
                continue;
            }
            if (trimmed.StartsWith("<!--", StringComparison.Ordinal))
            {
                output.Add(Pad(padUnit, depth) + trimmed);
                if (!trimmed.Contains("-->")) inHtmlComment = true;
                i++;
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

            // Case labels align with the switch body; statements/markup inside a
            // case get one extra level until the next label or the switch closes.
            if (switches.TryPeek(out var current) &&
                depth == current.BodyDepth + (current.InCase ? 1 : 0))
            {
                if (trimmed == "}")
                {
                    if (current.InCase) depth--;
                    switches.Pop();
                }
                else if (IsCaseLabel(trimmed))
                {
                    if (current.InCase) depth--;
                    output.Add(Pad(padUnit, depth) + trimmed);
                    depth++;
                    current.InCase = true;
                    i++;
                    continue;
                }
            }

            // Indentation for a normal markup / Razor line.
            int delta = TagDelta(trimmed);
            bool leadingClose = trimmed.StartsWith("</", StringComparison.Ordinal) || trimmed[0] == '}';
            int dedent = delta < 0 ? -delta : (leadingClose ? 1 : 0);
            bool braceOpen = trimmed.EndsWith("{", StringComparison.Ordinal);
            int indent = (delta > 0 ? delta : 0) + (braceOpen ? 1 : 0);

            depth = Math.Max(0, depth - dedent);
            output.Add(Pad(padUnit, depth) + trimmed);
            depth = Math.Max(0, depth + indent);
            if ((trimmed == "{" && pendingSwitch) ||
                (IsSwitchDirective(trimmed) && trimmed.EndsWith('{')))
            {
                switches.Push(new SwitchBlock(depth));
                pendingSwitch = false;
            }
            else if (IsSwitchDirective(trimmed)) pendingSwitch = true;
            else pendingSwitch = false;
            i++;
        }

        return output;
    }

    private static string Pad(string unit, int depth) => depth <= 0 ? "" : string.Concat(Enumerable.Repeat(unit, depth));

    private sealed class SwitchBlock(int bodyDepth)
    {
        public int BodyDepth { get; } = bodyDepth;
        public bool InCase { get; set; }
    }

    private static bool IsSwitchDirective(string line) =>
        line.StartsWith("@switch", StringComparison.Ordinal) &&
        (line.Length == 7 || !char.IsLetterOrDigit(line[7]) && line[7] != '_');

    private static bool IsCaseLabel(string line) =>
        line.EndsWith(':') &&
        (line.StartsWith("case ", StringComparison.Ordinal) || line == "default:");

    private static bool ContainsCloseTag(string line, string tag) =>
        line.Contains("</" + tag, StringComparison.OrdinalIgnoreCase);

    private static readonly string[] RawElements = { "pre", "textarea", "script", "style" };

    private static bool StartsRawElement(string trimmed, out string name)
    {
        name = "";
        if (!trimmed.StartsWith('<') || trimmed.Length < 2 || trimmed[1] == '/') return false;
        foreach (var el in RawElements)
        {
            if (trimmed.StartsWith("<" + el, StringComparison.OrdinalIgnoreCase) &&
                (trimmed.Length == el.Length + 1 || !char.IsLetterOrDigit(trimmed[el.Length + 1])))
            {
                name = el;
                return true;
            }
        }
        return false;
    }

    internal static readonly HashSet<string> VoidElements = new(StringComparer.OrdinalIgnoreCase)
    {
        "area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta",
        "param", "source", "track", "wbr", "path", "polyline", "line", "circle",
        "rect", "polygon", "ellipse", "stop", "use", "image", "animate", "animateTransform",
        "clipPath", "defs", "linearGradient", "marker", "mask", "pattern", "radialGradient",
        "set", "symbol", "textPath", "tspan", "feBlend", "feColorMatrix", "feComponentTransfer",
        "feComposite", "feConvolveMatrix", "feDiffuseLighting", "feDisplacementMap", "feFlood",
        "feGaussianBlur", "feImage", "feMerge", "feMergeNode", "feMorphology", "feOffset",
        "feSpecularLighting", "feTile", "feTurbulence", "filter", "foreignObject",
    };

    /// <summary>Counts opening minus closing markup tags on one line, ignoring C# generics and comments.</summary>
    private static int TagDelta(string s)
    {
        int delta = 0, i = 0;
        while (i < s.Length)
        {
            int lt = s.IndexOf('<', i);
            if (lt < 0) break;

            char prev = lt > 0 ? s[lt - 1] : '\0';
            char next = lt + 1 < s.Length ? s[lt + 1] : '\0';
            bool close = next == '/';

            // A '<' glued to an identifier is a C# generic (List<Item>), not a tag -
            // but a closing tag right after text (hello</p>) is always a tag.
            bool nameStart = close || lt == 0 || char.IsWhiteSpace(prev) || prev is '>' or '"' or '\'' or '=';
            if (!nameStart) { i = lt + 1; continue; }

            if (next is '!' or '?') { i = SkipToGt(s, lt); continue; }

            int nameStart2 = close ? lt + 2 : lt + 1;
            string name = ReadName(s, nameStart2);
            if (name.Length == 0) { i = lt + 1; continue; }
            if (!LooksLikeMarkup(name)) { i = lt + 1; continue; }

            int gt = FindTagEnd(s, nameStart2 + name.Length);
            bool selfClose = gt > 0 && s[gt - 1] == '/';
            i = gt < 0 ? s.Length : gt + 1;

            if (close) delta--;
            else if (!selfClose && !VoidElements.Contains(name)) delta++;
        }
        return delta;
    }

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
        return KnownHtml.Contains(name);
    }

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
        "summary", "dialog", "template", "slot",
    };

    private static int FindTagEnd(string s, int from)
    {
        char quote = '\0';
        for (int j = from; j < s.Length; j++)
        {
            char c = s[j];
            if (quote != '\0') { if (c == quote) quote = '\0'; continue; }
            if (c is '"' or '\'') { quote = c; continue; }
            if (c == '>') return j;
        }
        return -1;
    }
}
