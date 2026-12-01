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
    public void MixedCodeBlocksAndSvgAreIdempotentAndPreserveNonWhitespace()
    {
        var random = new Random(20261201);
        for (int i = 0; i < 500; i++)
        {
            string source = GenerateMixedDocument(random);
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

    private static string GenerateMixedDocument(Random random)
    {
        var builder = new StringBuilder();
        int nodes = random.Next(1, 4);
        for (int i = 0; i < nodes; i++)
        {
            switch (random.Next(4))
            {
                case 0:
                    EmitMixedCodeBlock(builder, random);
                    break;
                case 1:
                    EmitSvg(builder, random);
                    break;
                case 2:
                    EmitMath(builder, random);
                    break;
                default:
                    EmitNode(builder, random, 0);
                    break;
            }
        }
        return builder.ToString();
    }

    // Bare C# statement headers with a same-line brace, mixed with markup.
    private static readonly string[] StatementHeaders =
    {
        "foreach (var item in Items) {",
        "if (count > 1) {",
        "for (var i = 0; i < 3; i++) {",
        "while (count < 0) {",
        "using (var scope = Scope()) {",
        "lock (gate) {",
    };

    private static void EmitMixedCodeBlock(StringBuilder builder, Random random)
    {
        builder.Append(Indent(random)).Append("@{").Append(NewLine(random));
        int statements = random.Next(1, 4);
        for (int i = 0; i < statements; i++)
            EmitStatement(builder, random, 0);
        builder.Append(Indent(random)).Append('}').Append(NewLine(random));
    }

    private static void EmitStatement(StringBuilder builder, Random random, int depth)
    {
        int kind = depth >= 2 ? random.Next(2) : random.Next(5);
        builder.Append(Indent(random));
        switch (kind)
        {
            case 0:
                builder.Append("var x").Append(depth).Append(" = ").Append(random.Next(10)).Append(';')
                    .Append(NewLine(random));
                break;
            case 1:
                builder.Append("<p>@count</p>").Append(NewLine(random));
                break;
            case 2:
                EmitElement(builder, random, depth + 1);
                break;
            case 3:
                builder.Append("do {").Append(NewLine(random));
                EmitStatement(builder, random, depth + 1);
                builder.Append(Indent(random)).Append("} while (false);").Append(NewLine(random));
                break;
            default:
                string header = StatementHeaders[random.Next(StatementHeaders.Length)];
                builder.Append(header).Append(NewLine(random));
                int body = random.Next(1, 3);
                for (int i = 0; i < body; i++)
                    EmitStatement(builder, random, depth + 1);
                builder.Append(Indent(random)).Append('}');
                if (header.StartsWith("if", StringComparison.Ordinal) && random.Next(2) == 0)
                {
                    builder.Append(" else {").Append(NewLine(random));
                    EmitStatement(builder, random, depth + 1);
                    builder.Append(Indent(random)).Append('}');
                }
                builder.Append(NewLine(random));
                break;
        }
    }

    private static readonly string[] SvgContainers =
    {
        "g", "defs", "clipPath", "mask", "linearGradient", "filter", "symbol", "text",
    };

    private static void EmitSvg(StringBuilder builder, Random random)
    {
        builder.Append(Indent(random)).Append("<svg viewBox=\"0 0 24 24\">").Append(NewLine(random));
        int children = random.Next(1, 4);
        for (int i = 0; i < children; i++)
            EmitSvgNode(builder, random, 1);
        builder.Append(Indent(random)).Append("</svg>").Append(NewLine(random));
    }

    private static void EmitSvgNode(StringBuilder builder, Random random, int depth)
    {
        builder.Append(Indent(random));
        int kind = depth >= 3 ? random.Next(4) : random.Next(6);
        switch (kind)
        {
            case 0:
                builder.Append("<path d=\"M0 0L1 1\" />");
                break;
            case 1:
                builder.Append("<circle cx=\"1\" cy=\"1\" r=\"1\"/>");
                break;
            case 2:
                builder.Append("<circle cx=\"2\" cy=\"2\" r=\"1\"></circle>");
                break;
            case 3:
                builder.Append("<stop offset=\"0\" />");
                break;
            default:
                string name = SvgContainers[random.Next(SvgContainers.Length)];
                builder.Append('<').Append(name).Append(" id=\"n").Append(depth).Append("\">")
                    .Append(NewLine(random));
                int children = random.Next(0, 3);
                for (int i = 0; i < children; i++)
                    EmitSvgNode(builder, random, depth + 1);
                builder.Append(Indent(random)).Append("</").Append(name).Append('>');
                break;
        }
        builder.Append(NewLine(random));
    }

    private static void EmitMath(StringBuilder builder, Random random)
    {
        builder.Append(Indent(random)).Append("<math>").Append(NewLine(random));
        builder.Append(Indent(random)).Append("<mrow>").Append(NewLine(random));
        int terms = random.Next(1, 4);
        for (int i = 0; i < terms; i++)
        {
            builder.Append(Indent(random)).Append(random.Next(3) switch
            {
                0 => "<mi>x</mi>",
                1 => "<mo>+</mo>",
                _ => "<mn>@count</mn>",
            }).Append(NewLine(random));
        }
        builder.Append(Indent(random)).Append("</mrow>").Append(NewLine(random));
        builder.Append(Indent(random)).Append("</math>").Append(NewLine(random));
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
