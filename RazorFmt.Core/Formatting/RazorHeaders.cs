using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace RazorFmt.Core.Formatting;

/// <summary>
/// Formats the C# inside common Razor control-flow headers (for example
/// <c>@if(x==1)</c>) with Roslyn. Only the parenthesised expression is touched;
/// the Razor keyword, braces, and any trailing content are preserved.
/// </summary>
internal static class RazorHeaders
{
    /// <summary>Headers can span a few lines, but a runaway scan is never formatted.</summary>
    private const int MaxHeaderLines = 40;

    private static readonly (string Prefix, string Statement)[] Headers =
    {
        // Longest / most specific prefixes first.
        ("@await foreach", "await foreach"),
        ("await foreach", "await foreach"),
        ("@else if", "if"),
        ("} else if", "if"),
        ("else if", "if"),
        ("@foreach", "foreach"),
        ("@for", "for"),
        ("@while", "while"),
        ("@switch", "switch"),
        ("@using", "using"),
        ("@lock", "lock"),
        ("@catch", "catch"),
        ("catch", "catch"),
        ("@if", "if"),
    };

    /// <summary>
    /// Keywords that open a Razor C# block when their line ends with <c>{</c>.
    /// Includes the keywords whose header has no parentheses (<c>else</c>,
    /// <c>try</c>, <c>finally</c>).
    /// </summary>
    private static readonly string[] BlockKeywords =
    {
        "@await foreach", "await foreach", "@else if", "} else if", "else if",
        "@foreach", "@for", "@while", "@switch", "@using", "@lock",
        "@try", "@finally", "@else", "catch", "else", "finally", "try", "@catch", "@if",
    };

    public static string? Format(string line, CSharpBlockFormatter formatter, FormatterOptions options)
    {
        if (!TryFindStart(line, out string statementKind, out int open))
            return null;

        int close = CSharpBlockFormatter.FindMatchingParen(line, open);
        if (close < 0) return null;

        string inner = line[(open + 1)..close];
        if (inner.Length == 0) return null;

        string statement = statementKind == "catch"
            ? $"try {{ }} catch ({inner}) {{ }}"
            : $"{statementKind} ({inner}) {{ }}";

        string? formattedInner = formatter.FormatHeaderExpression(statement, options);
        if (formattedInner is null || !SameNonWhitespace(inner, formattedInner))
            return null;

        string head = line[..open].TrimEnd();
        string suffix = line[(close + 1)..].TrimStart();
        return suffix.Length == 0
            ? $"{head} ({formattedInner})"
            : $"{head} ({formattedInner}) {suffix}";
    }

    /// <summary>
    /// True when the line starts with a recognised Razor control-flow header and
    /// its <c>(</c> position, even if the closing <c>)</c> is on a later line.
    /// </summary>
    internal static bool TryFindStart(string line, out string statementKind, out int open)
    {
        foreach (var (prefix, statement) in Headers)
        {
            if (!line.StartsWith(prefix, StringComparison.Ordinal))
                continue;
            if (line.Length > prefix.Length &&
                (char.IsLetterOrDigit(line[prefix.Length]) || line[prefix.Length] == '_'))
                continue;

            int at = prefix.Length;
            while (at < line.Length && char.IsWhiteSpace(line[at])) at++;
            if (at >= line.Length || line[at] != '(')
                continue;

            statementKind = statement;
            open = at;
            return true;
        }

        statementKind = "";
        open = -1;
        return false;
    }

    /// <summary>True when the line begins with a Razor keyword that can open a block.</summary>
    internal static bool StartsBlock(string line)
    {
        if (line.Length > 0 && line[0] == '}') return true;

        foreach (var keyword in BlockKeywords)
        {
            if (!line.StartsWith(keyword, StringComparison.Ordinal)) continue;
            if (line.Length == keyword.Length) return true;
            char after = line[keyword.Length];
            if (!char.IsLetterOrDigit(after) && after != '_') return true;
        }
        return false;
    }

    /// <summary>
    /// Finds the line where the header opening at <paramref name="open"/> closes.
    /// Continuation lines must stay expression-like: a line that starts with
    /// markup or a new Razor transition ends the search instead of guessing.
    /// Returns -1 when the header cannot be completed.
    /// </summary>
    internal static int FindSpanEnd(string[] lines, int from, int open, out string joined)
    {
        string text = lines[from].Trim();
        joined = text;
        int last = Math.Min(lines.Length - 1, from + MaxHeaderLines);

        for (int line = from + 1; line <= last; line++)
        {
            string next = lines[line].Trim();
            if (next.Length > 0 && (next[0] == '<' || next[0] == '@'))
            {
                joined = text;
                return -1;
            }

            joined = text = text + "\n" + next;
            if (CSharpBlockFormatter.FindMatchingParen(text, open) >= 0) return line;
        }

        joined = text;
        return -1;
    }

    /// <summary>
    /// Joining lines is only safe when no line comment and no multi-line literal
    /// crosses a line break: both would change meaning when the break disappears.
    /// </summary>
    internal static bool CanJoinLines(string text)
    {
        var root = CSharpSyntaxTree.ParseText(text).GetRoot();

        foreach (var trivia in root.DescendantTrivia())
        {
            if (trivia.IsKind(SyntaxKind.SingleLineCommentTrivia) ||
                trivia.IsKind(SyntaxKind.MultiLineCommentTrivia))
                return false;
        }

        foreach (var token in root.DescendantTokens())
        {
            if (token.Text.IndexOfAny(['\n', '\r']) >= 0) return false;
        }

        return true;
    }

    /// <summary>Collapses the found header span onto one line for Roslyn formatting.</summary>
    internal static string Collapse(string text) => text.Replace("\r", "").Replace('\n', ' ');

    private static bool SameNonWhitespace(string left, string right)
    {
        static string Strip(string s) => new(s.Where(c => !char.IsWhiteSpace(c)).ToArray());
        return Strip(left) == Strip(right);
    }
}
