using RazorFmt.Core;

namespace RazorFmt.Core.Tests;

public class SafetyTests
{
    private readonly RazorFormatter _formatter = new();

    [Theory]
    [InlineData("<div>\n<span>text\n</div>\n", "RF020")]
    [InlineData("<div>\n<span>text\n", "RF021")]
    [InlineData("</div>\n", "RF020")]
    [InlineData("@if (ok)\n{\n<p>hello</p>\n", "RF025")]
    [InlineData("}\n", "RF022")]
    [InlineData("@code {\nint x=1;\n", "RF011")]
    [InlineData("@code { private int x=1; } trailing\n", "RF013")]
    [InlineData("@{ <p>x</p> }\n", "RF013")]
    [InlineData("@functions {\nint x=1;\n} trailing\n", "RF013")]
    [InlineData("<div\nclass=\"bad\"\n", "RF023")]
    [InlineData("@if (a &&\n<div>x</div>\n", "RF026")]
    [InlineData("<div>\n@(\n  x\n<p>y</p>\n</div>\n", "RF026")]
    [InlineData("<div>\n@Foo(\n  x\n<p>y</p>\n</div>\n", "RF026")]
    public void MalformedOrUnsupportedInputFailsWithoutChangingSource(string source, string code)
    {
        var result = _formatter.Format(source);
        Assert.False(result.Success);
        Assert.Equal(source, result.FormattedText);
        Assert.Contains(result.Diagnostics, d => d.Code == code);
    }

    [Fact]
    public void FailedFormattingPreservesOriginalLineEndings()
    {
        const string source = "<div>\r\n<span>oops\r\n</div>\r\n";
        var result = _formatter.Format(source);
        Assert.False(result.Success);
        Assert.Equal(source, result.FormattedText);
    }

    [Fact]
    public void ClosingTagsInsideCommentsAndRawTextAreIgnored()
    {
        const string source = "<div>\n<!-- </div> -->\n<script>\nconst s = '</div>';\n</script>\n</div>\n";
        var result = _formatter.Format(source);
        Assert.True(result.Success, string.Join(", ", result.Diagnostics));
    }

    [Fact]
    public void FixtureCorpusIsIdempotentAndPreservesNonWhitespace()
    {
        string fixtureDir = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        var files = Directory.GetFiles(fixtureDir, "*.razor")
            .Concat(Directory.GetFiles(fixtureDir, "*.cshtml"))
            .Order()
            .ToArray();
        Assert.NotEmpty(files);
        foreach (var path in files)
        {
            var source = File.ReadAllText(path);
            var once = _formatter.Format(source);
            Assert.True(once.Success, $"{path}: {string.Join(", ", once.Diagnostics)}");
            var twice = _formatter.Format(once.FormattedText);
            Assert.True(twice.Success, $"{path}: {string.Join(", ", twice.Diagnostics)}");
            Assert.Equal(once.FormattedText, twice.FormattedText);
            Assert.Equal(WithoutWhitespace(source), WithoutWhitespace(once.FormattedText));
        }
    }

    private static string WithoutWhitespace(string value) =>
        new(value.Where(c => !char.IsWhiteSpace(c)).ToArray());
}
