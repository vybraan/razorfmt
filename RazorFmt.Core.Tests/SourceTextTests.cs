using System.Text;
using RazorFmt.Cli;
using RazorFmt.Core;

namespace RazorFmt.Core.Tests;

public class SourceTextTests
{
    private const string Razor = "<div>\n<p>@(a+b)</p>\n</div>\n";

    [Fact]
    public void Utf8WithoutBomRoundTrips()
    {
        var decoded = SourceText.Decode(new UTF8Encoding(false).GetBytes(Razor));
        Assert.Equal(Razor, decoded.Text);
        Assert.Empty(decoded.Preamble);
        Assert.Equal(Razor, Encoding.UTF8.GetString(SourceText.Encode(decoded.Text, decoded)));
    }

    [Fact]
    public void Utf8BomIsPreserved()
    {
        byte[] input = [0xEF, 0xBB, 0xBF, .. new UTF8Encoding(false).GetBytes(Razor)];
        var decoded = SourceText.Decode(input);
        Assert.Equal(Razor, decoded.Text);
        Assert.Equal(input, SourceText.Encode(decoded.Text, decoded));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Utf16BomIsPreserved(bool bigEndian)
    {
        byte[] preamble = bigEndian ? [0xFE, 0xFF] : [0xFF, 0xFE];
        byte[] input = [.. preamble, .. new UnicodeEncoding(bigEndian, false).GetBytes(Razor)];
        var decoded = SourceText.Decode(input);
        Assert.Equal(Razor, decoded.Text);
        Assert.Equal(input, SourceText.Encode(decoded.Text, decoded));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Utf32BomIsNotMistakenForUtf16(bool bigEndian)
    {
        byte[] preamble = bigEndian ? [0x00, 0x00, 0xFE, 0xFF] : [0xFF, 0xFE, 0x00, 0x00];
        byte[] input = [.. preamble, .. new UTF32Encoding(bigEndian, false).GetBytes(Razor)];
        var decoded = SourceText.Decode(input);
        Assert.Equal(Razor, decoded.Text);
        Assert.Equal(input, SourceText.Encode(decoded.Text, decoded));
    }

    [Fact]
    public void InvalidUtf8IsRejectedInsteadOfReplaced()
    {
        Assert.Throws<DecoderFallbackException>(() => SourceText.Decode([0xC3, 0x28]));
    }

    [Fact]
    public void TextWithNulCharactersIsRejected()
    {
        Assert.Throws<InvalidDataException>(() => SourceText.Decode(new byte[] { 0x3C, 0x00, 0x70, 0x00, 0x3E, 0x00 }));
    }

    [Theory]
    [InlineData("<p>x</p>\n", "\n")]
    [InlineData("<p>x</p>\r\n", "\r\n")]
    [InlineData("<p>x</p>\r", "\r")]
    [InlineData("<p>x</p>", "\n")]
    [InlineData("a\nb\r\nc", "\n")]
    public void DetectsTheFirstLineEnding(string text, string expected)
    {
        Assert.Equal(expected, SourceText.DetectNewLine(text));
    }

    [Fact]
    public void FormattingKeepsBomAndCrlf()
    {
        const string crlf = "<div>\r\n<p>@(a+b)</p>\r\n</div>\r\n";
        byte[] input = [0xEF, 0xBB, 0xBF, .. new UTF8Encoding(false).GetBytes(crlf)];
        var decoded = SourceText.Decode(input);
        var options = new FormatterOptions { NewLine = SourceText.DetectNewLine(decoded.Text) };
        var result = new RazorFormatter().Format(decoded.Text, options);
        Assert.True(result.Success, string.Join(", ", result.Diagnostics));

        byte[] output = SourceText.Encode(result.FormattedText, decoded);
        Assert.Equal([0xEF, 0xBB, 0xBF], output[..3]);
        Assert.Equal(
            "<div>\r\n    <p>@(a + b)</p>\r\n</div>\r\n",
            SourceText.Decode(output).Text);
    }
}
