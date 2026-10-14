using RazorFmt.Core;

namespace RazorFmt.Core.Tests;

public class RazorFormatterTests
{
    private static readonly RazorFormatter Fmt = new();

    private static string F(string src, FormatterOptions? o = null) => Fmt.Format(src, o).FormattedText;

    [Fact]
    public void NestsMarkupByDepth()
    {
        var input = "<div>\n<p>hello</p>\n</div>\n";
        var expected =
            "<div>\n" +
            "    <p>hello</p>\n" +
            "</div>\n";
        Assert.Equal(expected, F(input));
    }

    [Fact]
    public void IndentsRazorIfBlock()
    {
        var input = "@if (ok)\n{\n<p>yes</p>\n}\n";
        var expected =
            "@if (ok)\n" +
            "{\n" +
            "    <p>yes</p>\n" +
            "}\n";
        Assert.Equal(expected, F(input));
    }

    [Fact]
    public void IndentsMultilineSwitchCasesAndResetsAfterSwitch()
    {
        const string input = "@switch (status)\n{\ncase Status.Active:\n<span>Active</span>\nbreak;\ndefault:\n<span>Other</span>\nbreak;\n}\n<p>After</p>\n";
        const string expected = "@switch (status)\n{\n    case Status.Active:\n        <span>Active</span>\n        break;\n    default:\n        <span>Other</span>\n        break;\n}\n<p>After</p>\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(F(input)));
    }

    [Fact]
    public void SwitchInsideMarkupWithNestedRazorBlockKeepsCaseAlignment()
    {
        const string input = "<div>\n@switch (value) {\ncase 1:\n@if (ready)\n{\n<p>Yes</p>\n}\nbreak;\ncase 2:\n<p>Two</p>\nbreak;\n}\n</div>\n";
        const string expected = "<div>\n    @switch (value) {\n        case 1:\n            @if (ready)\n            {\n                <p>Yes</p>\n            }\n            break;\n        case 2:\n            <p>Two</p>\n            break;\n    }\n</div>\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(F(input)));
    }

    [Fact]
    public void CaseLikeTextOutsideSwitchIsNotReindented()
    {
        const string input = "<div>\ncase 1:\n<span>Text</span>\n</div>\n";
        const string expected = "<div>\n    case 1:\n    <span>Text</span>\n</div>\n";
        Assert.Equal(expected, F(input));
    }

    [Fact]
    public void NestedSwitchRestoresOuterCaseIndentation()
    {
        const string input = "@switch (outer)\n{\ncase 1:\n@switch (inner)\n{\ncase 2:\n<p>Two</p>\nbreak;\n}\nbreak;\ndefault:\n<p>Other</p>\nbreak;\n}\n";
        const string expected = "@switch (outer)\n{\n    case 1:\n        @switch (inner)\n        {\n            case 2:\n                <p>Two</p>\n                break;\n        }\n        break;\n    default:\n        <p>Other</p>\n        break;\n}\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(F(input)));
    }

    [Fact]
    public void FormatsCodeBlockWithRoslyn()
    {
        var input = "@code {\nprivate bool active=true;\npublic int X {get;set;}\n}\n";
        var output = F(input);
        Assert.Contains("private bool active = true;", output);
        Assert.Contains("public int X { get; set; }", output);
        // Body indented one level under "@code {".
        Assert.Contains("\n    private bool active = true;", output);
        // Closing brace at column 0.
        Assert.EndsWith("\n}\n", output);
    }

    [Fact]
    public void FormatsFunctionsBlockWithRoslyn()
    {
        var input = "@functions {\npublic int Add(int a,int b){return a+b;}\n}\n";
        var output = F(input);
        // Roslyn normalises the spacing inside the @functions body.
        Assert.Contains("public int Add(int a, int b)", output);
        Assert.Contains("\n    public int Add", output);
    }

    [Fact]
    public void DoesNotTreatCodePrefixedIdentifierAsBlock()
    {
        // "@codeSample" must not be mistaken for "@code".
        var input = "@codeSample\n<div>x</div>\n";
        var result = Fmt.Format(input);
        Assert.DoesNotContain(result.Diagnostics, d => d.Code is "RF010" or "RF011");
    }

    [Fact]
    public void PreservesPreformattedWhitespace()
    {
        var input = "<pre>\n    keep   me\n\tand me\n</pre>\n";
        var output = F(input);
        Assert.Contains("    keep   me", output);
        Assert.Contains("\tand me", output);
    }

    [Fact]
    public void CollapsesBlankLines()
    {
        var input = "<div>\n\n\n\n<p>x</p>\n</div>\n";
        var expected =
            "<div>\n" +
            "\n" +
            "    <p>x</p>\n" +
            "</div>\n";
        Assert.Equal(expected, F(input));
    }

    [Fact]
    public void TrimsSurroundingBlankLines()
    {
        var input = "\n\n<div></div>\n\n\n";
        Assert.Equal("<div></div>\n", F(input));
    }

    [Theory]
    [InlineData("<div>\n<p>a</p>\n</div>\n")]
    [InlineData("@if (x)\n{\n<p>a</p>\n}\nelse\n{\n<p>b</p>\n}\n")]
    [InlineData("@code {\nint x=1;\n}\n")]
    [InlineData("<ul>\n<li>a</li>\n<li>b</li>\n</ul>\n")]
    [InlineData("@* comment *@\n<div></div>\n")]
    public void IsIdempotent(string src)
    {
        var once = F(src);
        var twice = F(once);
        Assert.Equal(once, twice);
    }

    [Fact]
    public void VoidAndSelfClosingTagsDoNotIndent()
    {
        var input = "<div>\n<br>\n<img src=\"x.png\">\n<MyComp />\n</div>\n";
        var expected =
            "<div>\n" +
            "    <br>\n" +
            "    <img src=\"x.png\">\n" +
            "    <MyComp />\n" +
            "</div>\n";
        Assert.Equal(expected, F(input));
    }

    [Fact]
    public void MultipleTagsOnOneLineNetToZero()
    {
        var input = "<ul>\n<li>a</li><li>b</li>\n</ul>\n";
        var expected =
            "<ul>\n" +
            "    <li>a</li><li>b</li>\n" +
            "</ul>\n";
        Assert.Equal(expected, F(input));
    }

    [Fact]
    public void UsesConfiguredIndent()
    {
        var input = "<div>\n<p>x</p>\n</div>\n";
        var expected =
            "<div>\n" +
            "  <p>x</p>\n" +
            "</div>\n";
        Assert.Equal(expected, F(input, new FormatterOptions { IndentSize = 2 }));
    }

    [Fact]
    public void TabsWhenRequested()
    {
        var input = "<div>\n<p>x</p>\n</div>\n";
        var expected = "<div>\n\t<p>x</p>\n</div>\n";
        Assert.Equal(expected, F(input, new FormatterOptions { UseTabs = true }));
    }

    [Fact]
    public void FailureReturnsOriginalAndDiagnostic()
    {
        // A @code block with no closing brace should be reported and left untouched.
        var input = "@code {\nint x = 1;\n";
        var result = Fmt.Format(input);
        Assert.False(result.Success);
        Assert.Equal(input, result.FormattedText);
        Assert.Contains(result.Diagnostics, d => d.Code == "RF011");
    }

    [Fact]
    public void PreservesHtmlComment()
    {
        var input = "<div>\n<!-- a comment -->\n<p>x</p>\n</div>\n";
        var expected =
            "<div>\n" +
            "    <!-- a comment -->\n" +
            "    <p>x</p>\n" +
            "</div>\n";
        Assert.Equal(expected, F(input));
    }

    [Fact]
    public void FormatsTheConversationExample()
    {
        var input = "@page \"/users\"\n" +
                    "@using System.Linq\n" +
                    "\n" +
                    "<div class=\"users\">\n" +
                    "    @foreach(var user in Users){\n" +
                    "    <UserCard Name=\"@user.Name\" />\n" +
                    "    }\n" +
                    "</div>\n" +
                    "\n" +
                    "@code {\n" +
                    "private bool active=true;\n" +
                    "}\n";

        var output = F(input);
        Assert.Contains("    <UserCard Name=\"@user.Name\" />\n", output);
        Assert.Contains("\n@code {\n", output);
        Assert.Contains("\n    private bool active = true;\n}\n", output); // Roslyn formatted + indented
    }

    private const string RichSample = """
        @page "/products"
        @inject IProductService Products
        @* a comment *@
        <PageTitle>Products</PageTitle>
        <section class="toolbar">
        <h1>Products</h1>
        <button @onclick="Refresh">Refresh</button>
        </section>
        <EditForm Model="@filter" OnValidSubmit="Apply">
        <InputText @bind-Value="filter.Name" />
        </EditForm>
        @if (loading)
        {
        <p>Loading…</p>
        }
        else
        {
        <table class="grid">
        <tbody>
        @foreach (var p in items)
        {
        <tr><td>@p.Name</td><td>@p.Price.ToString("C")</td></tr>
        }
        </tbody>
        </table>
        }
        @code {
        [Parameter] public string? Category { get; set; }
        private bool loading = true;
        private async Task Apply() { loading = false; await Task.CompletedTask; }
        }
        """;

    [Fact]
    public void RichSampleIsIdempotent()
    {
        var once = F(RichSample);
        var twice = F(once);
        Assert.Equal(once, twice);
    }

    [Fact]
    public void RichSamplePreservesNonWhitespace()
    {
        static string Strip(string s) => new(s.Where(c => !char.IsWhiteSpace(c)).ToArray());
        Assert.Equal(Strip(RichSample), Strip(F(RichSample)));
    }

    [Fact]
    public void RichSampleProducesNoDiagnostics()
    {
        var result = Fmt.Format(RichSample);
        Assert.True(result.Success);
        Assert.Empty(result.Diagnostics);
    }
}
