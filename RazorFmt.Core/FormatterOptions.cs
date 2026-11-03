namespace RazorFmt.Core;

/// <summary>
/// Options that control how <see cref="RazorFormatter"/> produces output.
/// </summary>
public sealed record FormatterOptions
{
    /// <summary>Number of spaces per indent level when <see cref="UseTabs"/> is false.</summary>
    public int IndentSize { get; init; } = 4;

    /// <summary>Indent with a single tab per level instead of spaces.</summary>
    public bool UseTabs { get; init; }

    /// <summary>Line ending written between output lines. Defaults to LF.</summary>
    public string NewLine { get; init; } = "\n";

    /// <summary>Collapse runs of blank lines and trim leading/trailing blank lines.</summary>
    public bool NormalizeBlankLines { get; init; } = true;

    /// <summary>Format the C# inside <c>@code</c> / <c>@functions</c> blocks with Roslyn.</summary>
    public bool FormatCSharp { get; init; } = true;

    /// <summary>
    /// Split lines that contain several adjacent tags into one line per tag.
    /// Opt-in because it can introduce whitespace between inline elements.
    /// </summary>
    public bool SplitTags { get; init; }

    /// <summary>Wrap long single-tag lines so each attribute gets its own line.</summary>
    public bool WrapAttributes { get; init; }

    /// <summary>Lines longer than this are wrapped when <see cref="WrapAttributes"/> is set.</summary>
    public int MaxLineLength { get; init; } = 120;

    /// <summary>
    /// Reflow C# blocks with Roslyn's normalized layout so one-line methods and
    /// statements become multiple lines.
    /// </summary>
    public bool SplitCode { get; init; }
}
