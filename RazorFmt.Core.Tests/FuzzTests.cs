using System.Text;
using RazorFmt.Core;

namespace RazorFmt.Core.Tests;

/// <summary>
/// Deterministic property tests. The generators are seeded so a failure can be
/// reproduced from the reported case number.
/// </summary>
public class FuzzTests
{
    private readonly RazorFormatter _formatter = new();

    [Fact]
    public void WellFormedDocumentsAreIdempotentAndPreserveNonWhitespace()
    {
        var random = new Random(20261104);
        for (int i = 0; i < 500; i++)
        {
            string source = GenerateDocument(random);
            var options = OptionsFor(i);

            var once = _formatter.Format(source, options);
            Assert.True(once.Success, Case(i, source, once.Diagnostics));

            Assert.Equal(WithoutWhitespace(source), WithoutWhitespace(once.FormattedText));

            var twice = _formatter.Format(once.FormattedText, options);
            Assert.True(twice.Success, Case(i, once.FormattedText, twice.Diagnostics));
            Assert.Equal(once.FormattedText, twice.FormattedText);
        }
    }

    [Fact]
    public void MalformedInputsEitherFailClosedOrRemainStable()
    {
        var random = new Random(987654321);
        for (int i = 0; i < 1500; i++)
        {
            string source = GenerateNoise(random);
            var options = OptionsFor(i);
            var result = _formatter.Format(source, options);

            if (!result.Success)
            {
                Assert.NotEmpty(result.Diagnostics);
                Assert.Equal(source, result.FormattedText);
                continue;
            }

            var again = _formatter.Format(result.FormattedText, options);
            Assert.True(again.Success, Case(i, result.FormattedText, again.Diagnostics));
            Assert.Equal(result.FormattedText, again.FormattedText);
            Assert.Equal(WithoutWhitespace(source), WithoutWhitespace(result.FormattedText));
        }
    }

    private static FormatterOptions OptionsFor(int index)
    {
        var options = new FormatterOptions();
        if (index % 5 == 0) options = options with { SplitTags = true };
        if (index % 7 == 0) options = options with { WrapAttributes = true, MaxLineLength = 40 };
        if (index % 11 == 0) options = options with { SplitCode = true };
        if (index % 13 == 0) options = options with { UseTabs = true, IndentSize = 2 };
        return options;
    }

    private static string Case(int index, string source, IReadOnlyList<FormatterDiagnostic> diagnostics) =>
        $"case {index} ({string.Join(", ", diagnostics)})\n{source}";

    private static string WithoutWhitespace(string value) =>
        new(value.Where(c => !char.IsWhiteSpace(c)).ToArray());

    private static readonly string[] ElementNames =
    {
        "div", "span", "section", "article", "button", "MyComponent", "main", "header",
    };

    private static string GenerateDocument(Random random)
    {
        var builder = new StringBuilder();
        int nodes = random.Next(1, 5);
        for (int i = 0; i < nodes; i++)
            EmitNode(builder, random, 0);

        if (random.Next(3) == 0)
            EmitCodeBlock(builder, random);

        return builder.ToString();
    }

    private static void EmitNode(StringBuilder builder, Random random, int depth)
    {
        builder.Append(Indent(random));
        switch (random.Next(11))
        {
            case 0:
            case 1:
            case 2:
                EmitElement(builder, random, depth);
                break;
            case 3:
                builder.Append(Text(random)).Append(NewLine(random));
                break;
            case 4:
                builder.Append(RazorExpression(random)).Append(NewLine(random));
                break;
            case 5:
                builder.Append(random.Next(2) == 0 ? "<!-- note -->" : "@* note *@")
                    .Append(NewLine(random));
                break;
            case 6:
                EmitConditional(builder, random, depth);
                break;
            case 7:
                EmitRawElement(builder, random);
                break;
            case 8:
                builder.Append("<input type=\"text\" class=\"field\" />").Append(NewLine(random));
                break;
            case 9:
                builder.Append("@:").Append(Text(random)).Append(NewLine(random));
                break;
            default:
                EmitElement(builder, random, depth);
                break;
        }
    }

    private static void EmitElement(StringBuilder builder, Random random, int depth)
    {
        string name = ElementNames[random.Next(ElementNames.Length)];
        builder.Append('<').Append(name).Append(Attributes(random)).Append('>');
        builder.Append(NewLine(random));

        int children = random.Next(0, 4);
        for (int i = 0; i < children; i++)
            EmitNode(builder, random, depth + 1);

        builder.Append(Indent(random)).Append("</").Append(name).Append('>');
        builder.Append(NewLine(random));
    }

    private static void EmitConditional(StringBuilder builder, Random random, int depth)
    {
        builder.Append("@if (count > ").Append(random.Next(0, 5)).Append(')').Append(NewLine(random));
        builder.Append(Indent(random)).Append('{').Append(NewLine(random));
        EmitNode(builder, random, depth + 1);
        builder.Append(Indent(random)).Append('}').Append(NewLine(random));
    }

    private static void EmitRawElement(StringBuilder builder, Random random)
    {
        string name = random.Next(2) == 0 ? "pre" : "textarea";
        builder.Append('<').Append(name).Append('>').Append(NewLine(random));
        builder.Append("  keep  this  spacing").Append(NewLine(random));
        builder.Append("</").Append(name).Append('>').Append(NewLine(random));
    }

    private static void EmitCodeBlock(StringBuilder builder, Random random)
    {
        builder.Append(Indent(random)).Append("@code {").Append(NewLine(random));
        builder.Append(Indent(random)).Append("private int count = ").Append(random.Next(0, 5)).Append(';')
            .Append(NewLine(random));
        if (random.Next(2) == 0)
        {
            builder.Append(Indent(random)).Append("private string Name() => \"value\";")
                .Append(NewLine(random));
        }
        if (random.Next(3) == 0)
        {
            builder.Append(Indent(random)).Append("private RenderFragment Kpi() => @<div class=\"kpi\">")
                .Append(NewLine(random));
            builder.Append(Indent(random)).Append("<span>@count</span>").Append(NewLine(random));
            builder.Append(Indent(random)).Append("</div>;").Append(NewLine(random));
        }
        builder.Append(Indent(random)).Append('}').Append(NewLine(random));
    }

    private static string Attributes(Random random) => random.Next(6) switch
    {
        0 => string.Empty,
        1 => " class=\"box\"",
        2 => " class=\"box\" id=\"main\"",
        3 => " Value=\"a+b\" Count=\"@count\"",
        4 => " title=\"@(1 + 2)\"",
        _ => " @onclick=\"() => Count++\"",
    };

    private static string Text(Random random) => random.Next(6) switch
    {
        0 => "hello",
        1 => "a &amp; b",
        2 => "text with spaces",
        3 => "1 + 2 = 3",
        4 => "@value",
        _ => "done",
    };

    private static string RazorExpression(Random random) => random.Next(5) switch
    {
        0 => "@(1 + 2)",
        1 => "@DateTime.Now.Year",
        2 => "@value",
        3 => "@(count * 2)",
        _ => "@(name)",
    };

    private static string Indent(Random random) => random.Next(4) switch
    {
        0 => string.Empty,
        1 => " ",
        2 => "    ",
        _ => "\t",
    };

    private static string NewLine(Random random) => random.Next(4) == 0 ? "\r\n" : "\n";

    private static readonly string[] NoiseTokens =
    {
        "<", ">", "</", "/>", "@", "@(", "@code", "@if", "(", ")", "{", "}",
        "[", "]", "\"", "'", "=", " ", "  ", "\t", "\n", "\r\n", "<!--", "-->",
        "@*", "*@", "@:", "div", "span", "p", "text", "if", "else", "code",
        "functions", "&amp;", "x", "1", "+", "=>", ":", "await", "foreach",
    };

    private static string GenerateNoise(Random random)
    {
        var builder = new StringBuilder();
        int tokens = random.Next(1, 40);
        for (int i = 0; i < tokens; i++)
            builder.Append(NoiseTokens[random.Next(NoiseTokens.Length)]);
        return builder.ToString();
    }
}
