namespace RazorFmt.Core;

/// <summary>A non-fatal problem encountered while formatting.</summary>
/// <param name="Code">Stable short code, e.g. <c>RF001</c>.</param>
/// <param name="Message">Human-readable description.</param>
/// <param name="Line">1-based source line the diagnostic refers to, or 0 if unknown.</param>
public sealed record FormatterDiagnostic(string Code, string Message, int Line = 0);

/// <summary>
/// Outcome of a format operation. When <see cref="Success"/> is false the input was
/// left untouched (<see cref="FormattedText"/> equals the original source).
/// </summary>
public sealed record FormattingResult(
    string FormattedText,
    IReadOnlyList<FormatterDiagnostic> Diagnostics,
    bool Success);
