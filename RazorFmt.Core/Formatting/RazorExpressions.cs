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
    /// Finds same-line <c>@( ... )</c> spans, ignoring escaped <c>@@(</c>.
    /// The span covers the <c>@</c> through the closing <c>)</c>.
    /// </summary>
    internal static List<(int Start, int End)> FindSpans(string line)
    {
        var spans = new List<(int Start, int End)>();
        if (!line.Contains("@(", StringComparison.Ordinal)) return spans;

        int pos = 0;
        while (true)
        {
            int at = line.IndexOf("@(", pos, StringComparison.Ordinal);
            if (at < 0) break;

            if (at > 0 && line[at - 1] == '@')
            {
                pos = at + 2;
                continue;
            }

            int close = CSharpBlockFormatter.FindMatchingParen(line, at + 1);
            if (close < 0) break;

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
