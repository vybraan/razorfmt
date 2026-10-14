namespace RazorFmt.Core;

/// <summary>
/// Formats Razor / Blazor source text. Implementations must be deterministic and
/// idempotent: <c>format(format(x)) == format(x)</c>.
/// </summary>
public interface IRazorFormatter
{
    /// <summary>Formats <paramref name="source"/> and returns the result plus diagnostics.</summary>
    FormattingResult Format(string source, FormatterOptions? options = null);
}
