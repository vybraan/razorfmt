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
    public void SplitTagsPutsAdjacentComponentsOnSeparateLines()
    {
        const string input = "<div><span>x</span><FluentButton>Go</FluentButton></div>\n";
        const string expected =
            "<div>\n" +
            "    <span>x</span>\n" +
            "    <FluentButton>Go</FluentButton>\n" +
            "</div>\n";
        var options = new FormatterOptions { SplitTags = true };
        Assert.Equal(expected, F(input, options));
        Assert.Equal(expected, F(expected, options));
    }

    [Fact]
    public void SplitTagsLeavesInlineSiblingsTogether()
    {
        const string input = "<div><span>a</span><span>b</span></div>\n";
        const string expected =
            "<div>\n" +
            "    <span>a</span><span>b</span>\n" +
            "</div>\n";
        var options = new FormatterOptions { SplitTags = true };
        Assert.Equal(expected, F(input, options));
        Assert.Equal(expected, F(expected, options));
    }

    [Fact]
    public void SplitTagsKeepsEmptyElementAndQuotedBoundaries()
    {
        const string input = "<div title=\"a><b\"><span></span></div>\n";
        const string expected =
            "<div title=\"a><b\">\n" +
            "    <span></span>\n" +
            "</div>\n";
        var options = new FormatterOptions { SplitTags = true };
        Assert.Equal(expected, F(input, options));
        Assert.Equal(expected, F(expected, options));
    }

    [Fact]
    public void SplitTagsBreaksInlineRazorBlock()
    {
        const string input = "@if (x) { <div>a</div> } else { <div>b</div> }\n";
        const string expected =
            "@if (x)\n" +
            "{\n" +
            "    <div>a</div>\n" +
            "}\n" +
            "else\n" +
            "{\n" +
            "    <div>b</div>\n" +
            "}\n";
        var options = new FormatterOptions { SplitTags = true };
        Assert.Equal(expected, F(input, options));
        Assert.Equal(expected, F(expected, options));
    }

    [Fact]
    public void SplitTagsKeepsBracesInMarkupText()
    {
        const string input = "@if (x) { <p>Count: {x}</p> }\n";
        const string expected =
            "@if (x)\n" +
            "{\n" +
            "    <p>Count: {x}</p>\n" +
            "}\n";
        var options = new FormatterOptions { SplitTags = true };
        Assert.Equal(expected, F(input, options));
        Assert.Equal(expected, F(expected, options));
    }

    [Fact]
    public void WrapAttributesWrapsLongTag()
    {
        const string input =
            "<FluentButton Appearance=\"ButtonAppearance.Primary\" Disabled=\"@_busy\" OnClick=\"SaveAsync\" />\n";
        const string expected =
            "<FluentButton Appearance=\"ButtonAppearance.Primary\"\n" +
            "    Disabled=\"@_busy\"\n" +
            "    OnClick=\"SaveAsync\" />\n";
        var options = new FormatterOptions { WrapAttributes = true, MaxLineLength = 40 };
        Assert.Equal(expected, F(input, options));
        Assert.Equal(expected, F(expected, options));
    }

    [Fact]
    public void WrapAttributesHandlesSelfClosingTag()
    {
        const string input =
            "<FluentIcon Value=\"@(new Icons.Regular.Size20.Add())\" Color=\"Color.Default\" />\n";
        const string expected =
            "<FluentIcon Value=\"@(new Icons.Regular.Size20.Add())\"\n" +
            "    Color=\"Color.Default\" />\n";
        var options = new FormatterOptions { WrapAttributes = true, MaxLineLength = 40 };
        Assert.Equal(expected, F(input, options));
        Assert.Equal(expected, F(expected, options));
    }

    [Fact]
    public void WrapAttributesWrapsTagWithContent()
    {
        const string input =
            "<FluentStack Orientation=\"Orientation.Vertical\" VerticalGap=\"12\" Style=\"padding:12px;\">x</FluentStack>\n";
        const string expected =
            "<FluentStack Orientation=\"Orientation.Vertical\"\n" +
            "    VerticalGap=\"12\"\n" +
            "    Style=\"padding:12px;\">x</FluentStack>\n";
        var options = new FormatterOptions { WrapAttributes = true, MaxLineLength = 20 };
        Assert.Equal(expected, F(input, options));
        Assert.Equal(expected, F(expected, options));
    }

    [Fact]
    public void WrapAttributesWrapsTagWithChildMarkup()
    {
        const string input =
            "<div class=\"panel\" data-x=\"123\" title=\"hello\"><span>x</span></div>\n";
        const string expected =
            "<div class=\"panel\"\n" +
            "    data-x=\"123\"\n" +
            "    title=\"hello\"><span>x</span></div>\n";
        var options = new FormatterOptions { WrapAttributes = true, MaxLineLength = 20 };
        Assert.Equal(expected, F(input, options));
        Assert.Equal(expected, F(expected, options));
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
    public void ClosingBraceWithTrailingCommentStillClosesTheBlock()
    {
        const string input =
            "<div>\n" +
            "@foreach (var item in items)\n" +
            "{\n" +
            "<p>@item.Name</p>\n" +
            "} // end foreach\n" +
            "<p>after</p>\n" +
            "</div>\n";
        const string expected =
            "<div>\n" +
            "    @foreach (var item in items)\n" +
            "    {\n" +
            "        <p>@item.Name</p>\n" +
            "    } // end foreach\n" +
            "    <p>after</p>\n" +
            "</div>\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void SwitchClosingBraceWithTrailingCommentResetsCaseDepth()
    {
        const string input =
            "@switch (kind)\n" +
            "{\n" +
            "case Kind.A:\n" +
            "<p>a</p>\n" +
            "break;\n" +
            "} // end switch\n" +
            "<span>after</span>\n";
        const string expected =
            "@switch (kind)\n" +
            "{\n" +
            "    case Kind.A:\n" +
            "        <p>a</p>\n" +
            "        break;\n" +
            "} // end switch\n" +
            "<span>after</span>\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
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
    public void InlineCaseLabelsKeepTheirBodyIndented()
    {
        const string input = "@switch (x)\n{\ncase 1: <span>One</span>\nbreak;\ndefault: <span>Other</span>\nbreak;\n}\n";
        const string expected = "@switch (x)\n{\n    case 1: <span>One</span>\n        break;\n    default: <span>Other</span>\n        break;\n}\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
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

    [Theory]
    [InlineData("@if(x==1)", "@if (x == 1)")]
    [InlineData("@foreach(var item in items.Where(x=>x.Active))", "@foreach (var item in items.Where(x => x.Active))")]
    [InlineData("@await foreach(var item in stream)", "@await foreach (var item in stream)")]
    [InlineData("else if(count>0)", "else if (count > 0)")]
    [InlineData("@for(int i=0;i<10;i++)", "@for (int i = 0; i < 10; i++)")]
    [InlineData("@while(x<10)", "@while (x < 10)")]
    [InlineData("@switch(value)", "@switch (value)")]
    [InlineData("@using(var d = Begin())", "@using (var d = Begin())")]
    [InlineData("@lock(sync)", "@lock (sync)")]
    [InlineData("@catch(Exception ex)", "@catch (Exception ex)")]
    public void FormatsRazorHeaderExpressionWithRoslyn(string header, string expected)
    {
        var result = Fmt.Format(header + "\n{\n<p>x</p>\n}\n");
        Assert.True(result.Success, string.Join(", ", result.Diagnostics));
        Assert.StartsWith(expected + "\n", result.FormattedText);
    }

    [Fact]
    public void FormatsHeaderWithoutChangingParenthesesInsideStrings()
    {
        var input = "@if(label.Contains(\")\"))\n{\n<p>x</p>\n}\n";
        var expected = "@if (label.Contains(\")\"))\n{\n    <p>x</p>\n}\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void HeaderFormattingPreservesWhitespaceInsideStrings()
    {
        var input = "@if(label==\"a  b\")\n{\n<p>x</p>\n}\n";
        var output = F(input);
        Assert.Contains("@if (label == \"a  b\")", output);
    }

    [Fact]
    public void DoesNotTreatMarkupInHeaderStringsAsTags()
    {
        const string input =
            "<div>\n" +
            "@foreach (var i in items.Where(x => x.Name.Contains(\"<div>\")))\n" +
            "{\n" +
            "<p>@i</p>\n" +
            "}\n" +
            "<span>after</span>\n" +
            "</div>\n";
        const string expected =
            "<div>\n" +
            "    @foreach (var i in items.Where(x => x.Name.Contains(\"<div>\")))\n" +
            "    {\n" +
            "        <p>@i</p>\n" +
            "    }\n" +
            "    <span>after</span>\n" +
            "</div>\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void DoesNotTreatMarkupInHeaderStringsAsRawElement()
    {
        const string input =
            "<div>\n" +
            "@if (url.Contains(\"<script>\"))\n" +
            "{\n" +
            "<p>x</p>\n" +
            "}\n" +
            "<span>after</span>\n" +
            "</div>\n";
        const string expected =
            "<div>\n" +
            "    @if (url.Contains(\"<script>\"))\n" +
            "    {\n" +
            "        <p>x</p>\n" +
            "    }\n" +
            "    <span>after</span>\n" +
            "</div>\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void AllowsGenericMethodCallInText()
    {
        const string input = "<div>\n<p>@Foo<Bar>()</p>\n<span>after</span>\n</div>\n";
        const string expected = "<div>\n    <p>@Foo<Bar>()</p>\n    <span>after</span>\n</div>\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void JoinsShortMultilineHeader()
    {
        const string input = "@if (model.IsActive\n    && model.Count>0)\n{\n<p>ok</p>\n}\n";
        const string expected = "@if (model.IsActive && model.Count > 0)\n{\n    <p>ok</p>\n}\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void KeepsLongMultilineHeaderAndIndentsContinuationLines()
    {
        const string input =
            "@if (customer is not null\n" +
            "    && customer.Orders.Any(order => order.Status == OrderStatus.Active)\n" +
            "    && customer.Orders.Count > 0)\n" +
            "{\n" +
            "<p>ok</p>\n" +
            "}\n";
        const string expected =
            "@if (customer is not null\n" +
            "    && customer.Orders.Any(order => order.Status == OrderStatus.Active)\n" +
            "    && customer.Orders.Count > 0)\n" +
            "{\n" +
            "    <p>ok</p>\n" +
            "}\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void FormatsElseIfElseAndCatchWithBraceOnTheSameLine()
    {
        const string input =
            "<div>\n" +
            "@if (a) {\n" +
            "<p>x</p>\n" +
            "}\n" +
            "else if(c>0) {\n" +
            "<p>y</p>\n" +
            "}\n" +
            "else {\n" +
            "<p>n</p>\n" +
            "}\n" +
            "@try {\n" +
            "<p>t</p>\n" +
            "}\n" +
            "catch (Exception ex) {\n" +
            "<p>@ex.Message</p>\n" +
            "}\n" +
            "finally {\n" +
            "<p>f</p>\n" +
            "}\n" +
            "</div>\n";
        const string expected =
            "<div>\n" +
            "    @if (a) {\n" +
            "        <p>x</p>\n" +
            "    }\n" +
            "    else if (c > 0) {\n" +
            "        <p>y</p>\n" +
            "    }\n" +
            "    else {\n" +
            "        <p>n</p>\n" +
            "    }\n" +
            "    @try {\n" +
            "        <p>t</p>\n" +
            "    }\n" +
            "    catch (Exception ex) {\n" +
            "        <p>@ex.Message</p>\n" +
            "    }\n" +
            "    finally {\n" +
            "        <p>f</p>\n" +
            "    }\n" +
            "</div>\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void FormatsLeadingCloseElseIfHeader()
    {
        const string input = "@if (a) {\n<p>x</p>\n} else if(b>0) {\n<p>y</p>\n}\n";
        const string expected = "@if (a) {\n    <p>x</p>\n} else if (b > 0) {\n    <p>y</p>\n}\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void JoinsMultilineLeadingCloseElseIfHeader()
    {
        const string input = "@if (a) {\n<p>x</p>\n} else if (b\n    && c) {\n<p>y</p>\n}\n";
        const string expected = "@if (a) {\n    <p>x</p>\n} else if (b && c) {\n    <p>y</p>\n}\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void MultilineHeaderWithTrailingBraceClosesItsBlock()
    {
        const string input = "@if (a\n    && b) {\n<p>x</p>\n}\n<p>after</p>\n";
        const string expected = "@if (a && b) {\n    <p>x</p>\n}\n<p>after</p>\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void FormatsExplicitRazorExpressionInText()
    {
        Assert.Equal("<p>Total: @(price * 1.2)</p>\n", F("<p>Total: @(price*1.2)</p>\n"));
    }

    [Fact]
    public void FormatsExplicitRazorExpressionInAttribute()
    {
        const string input = "<FluentButton OnClick=\"@(()=>Select(item.Id))\">Go</FluentButton>\n";
        const string expected = "<FluentButton OnClick=\"@(() => Select(item.Id))\">Go</FluentButton>\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void FormatsMultipleRazorExpressionsOnOneLine()
    {
        Assert.Equal("<p>@(a) and @(b * 2)</p>\n", F("<p>@(a) and @(b*2)</p>\n"));
    }

    [Fact]
    public void LeavesEscapedRazorExpressionAlone()
    {
        const string input = "<p>Literal: @@(a  +  b)</p>\n";
        Assert.Equal(input, F(input));
    }

    [Fact]
    public void DoesNotFormatMultilineRazorExpression()
    {
        const string input = "<p>@(\nprice*1.2)\n</p>\n";
        var output = F(input);
        Assert.Contains("@(", output);
        Assert.Contains("price*1.2)", output);
        Assert.DoesNotContain("price * 1.2", output);
    }

    [Fact]
    public void PreservesMultilineExpressionBodyAndResumesMarkup()
    {
        const string input =
            "<div>\n" +
            "<p>@(\n" +
            "  new\n" +
            "  {\n" +
            "      A = 1\n" +
            "  }\n" +
            ")</p>\n" +
            "<span>after</span>\n" +
            "</div>\n";
        const string expected =
            "<div>\n" +
            "    <p>@(\n" +
            "      new\n" +
            "      {\n" +
            "          A = 1\n" +
            "      }\n" +
            "    )</p>\n" +
            "    <span>after</span>\n" +
            "</div>\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void DoesNotTreatMarkupInsideMultilineExpressionAsTags()
    {
        const string input =
            "<div>\n" +
            "<p>Total: @(\n" +
            "  items.Select(x => x.Name == \"<b>\").Count()\n" +
            ")</p>\n" +
            "<span>after</span>\n" +
            "</div>\n";
        const string expected =
            "<div>\n" +
            "    <p>Total: @(\n" +
            "      items.Select(x => x.Name == \"<b>\").Count()\n" +
            "    )</p>\n" +
            "    <span>after</span>\n" +
            "</div>\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void PreservesMultilineImplicitExpressionBody()
    {
        const string input =
            "<div>\n" +
            "@Foo(\n" +
            "  x\n" +
            ")\n" +
            "<span>after</span>\n" +
            "</div>\n";
        const string expected =
            "<div>\n" +
            "    @Foo(\n" +
            "      x\n" +
            "    )\n" +
            "    <span>after</span>\n" +
            "</div>\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void DoesNotTreatMarkupInsideMultilineImplicitExpressionAsTags()
    {
        const string input =
            "<div>\n" +
            "@Model.Items.Where(x =>\n" +
            "    x.Name == \"<div>\")\n" +
            "<span>after</span>\n" +
            "</div>\n";
        const string expected =
            "<div>\n" +
            "    @Model.Items.Where(x =>\n" +
            "        x.Name == \"<div>\")\n" +
            "    <span>after</span>\n" +
            "</div>\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void PreservesMultilineAwaitedExpressionBody()
    {
        const string input =
            "<div>\n" +
            "@await Foo(\n" +
            "  x\n" +
            ")\n" +
            "<span>after</span>\n" +
            "</div>\n";
        const string expected =
            "<div>\n" +
            "    @await Foo(\n" +
            "      x\n" +
            "    )\n" +
            "    <span>after</span>\n" +
            "</div>\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void IgnoresMarkupInsideRazorExpressionStrings()
    {
        const string input = "<div>\n<p>@(\"<div>\")</p>\n<span>after</span>\n</div>\n";
        const string expected = "<div>\n    <p>@(\"<div>\")</p>\n    <span>after</span>\n</div>\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void IgnoresMarkupInsideImplicitExpressionStrings()
    {
        const string input = "<div>\n<p>@Foo(\"<div>\")</p>\n<span>after</span>\n</div>\n";
        const string expected = "<div>\n    <p>@Foo(\"<div>\")</p>\n    <span>after</span>\n</div>\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void IgnoresMarkupStringInImplicitExpressionAtLineStart()
    {
        const string input = "<div>\n@Foo(\"<span>\")\n<span>after</span>\n</div>\n";
        const string expected = "<div>\n    @Foo(\"<span>\")\n    <span>after</span>\n</div>\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void KeepsInlineTagsGluedToText()
    {
        const string input = "<div>\n<p>a<b>bold</b>c</p>\n<span>after</span>\n</div>\n";
        const string expected = "<div>\n    <p>a<b>bold</b>c</p>\n    <span>after</span>\n</div>\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void KeepsTagsAfterAnUnbalancedQuoteInText()
    {
        const string input = "<div>\n<p>He said \"hi</p>\n<span>after</span>\n</div>\n";
        const string expected = "<div>\n    <p>He said \"hi</p>\n    <span>after</span>\n</div>\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void IgnoresMarkupInExpressionAtStartOfLine()
    {
        const string input = "@(\"<div>\")\n<p>after</p>\n";
        Assert.Equal(input, F(input));
    }

    [Fact]
    public void DoesNotFormatDirectiveLikeIdentifier()
    {
        const string input = "@ifSomething(x==1)\n<div>x</div>\n";
        Assert.Equal(input, F(input));
    }

    [Fact]
    public void FormatsAttributeDirective()
    {
        const string input = "@attribute [Authorize(Roles=\"Admin,User\",Policy=\"X\")]\n";
        const string expected = "@attribute [Authorize(Roles = \"Admin,User\", Policy = \"X\")]\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void FormatsImplementsAndInheritsDirectives()
    {
        const string input = "@implements IDisposable,IFoo\n@inherits ComponentBase\n";
        const string expected = "@implements IDisposable, IFoo\n@inherits ComponentBase\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void FormatsTypeParameterDirective()
    {
        const string input = "@typeparam TItem:IComparable<TItem>\n@typeparam TKey:class,new()\n";
        const string expected = "@typeparam TItem : IComparable<TItem>\n@typeparam TKey : class, new()\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void LeavesUnsupportedDirectiveShapesAlone()
    {
        const string input =
            "@attribute [A] [B]\n" +
            "@typeparam T :\n" +
            "@implements\n" +
            "@inherits Base // comment\n";
        Assert.Equal(input, F(input));
    }

    [Fact]
    public void IndentsTextPseudoElementAndKeepsFollowingCodeAligned()
    {
        const string input = "<div>\n<text>\n<span>x</span>\n</text>\n</div>\n@if (ok)\n{\n<p>y</p>\n}\n";
        const string expected = "<div>\n    <text>\n        <span>x</span>\n    </text>\n</div>\n@if (ok)\n{\n    <p>y</p>\n}\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void MultilineSelfClosingTagDoesNotIndentFollowingMarkup()
    {
        const string input =
            "<div>\n" +
            "<MyComponent\n" +
            "    Foo=\"bar\"\n" +
            "    Baz=\"qux\"\n" +
            "/>\n" +
            "<span>after</span>\n" +
            "</div>\n";
        const string expected =
            "<div>\n" +
            "    <MyComponent\n" +
            "        Foo=\"bar\"\n" +
            "        Baz=\"qux\"\n" +
            "        />\n" +
            "    <span>after</span>\n" +
            "</div>\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void MultilineVoidTagIndentsAttributesWithoutIndentingFollowingMarkup()
    {
        const string input = "<div>\n<img\n    src=\"x.png\">\n<span>after</span>\n</div>\n";
        const string expected =
            "<div>\n" +
            "    <img\n" +
            "        src=\"x.png\">\n" +
            "    <span>after</span>\n" +
            "</div>\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void MultilineTagClosingLineUpdatesNestingForFollowingTags()
    {
        const string input =
            "<div>\n" +
            "<FluentButton\n" +
            "    OnClick=\"@(()=>Select(id))\">Go</FluentButton>\n" +
            "<text>@(x+1)</text>\n" +
            "</div>\n";
        const string expected =
            "<div>\n" +
            "    <FluentButton\n" +
            "        OnClick=\"@(() => Select(id))\">Go</FluentButton>\n" +
            "    <text>@(x + 1)</text>\n" +
            "</div>\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void OptionalEndTagsCloseImplicitlyWithoutLeakingDepth()
    {
        const string input = "<ul>\n<li>a\n<li>b\n</ul>\n<p>one\n<p>two\n";
        const string expected = "<ul>\n    <li>a\n    <li>b\n</ul>\n<p>one\n<p>two\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void ExplicitOptionalEndTagStillIndentsItsContent()
    {
        const string input = "<ul>\n<li>\n<span>x</span>\n</li>\n</ul>\n";
        const string expected = "<ul>\n    <li>\n        <span>x</span>\n    </li>\n</ul>\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void ParagraphClosesBeforeBlockElement()
    {
        const string input = "<p>text\n<div>x</div>\n<span>inline</span>\n";
        const string expected = "<p>text\n<div>x</div>\n<span>inline</span>\n";
        Assert.Equal(expected, F(input));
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
    public void PreservesMultilineStringContentInCodeBlock()
    {
        const string input =
            "@code {\n" +
            "private static string Html() => $@\"\n" +
            "<!doctype html>\n" +
            "<body>\n" +
            "  <p>@value</p>\n" +
            "</body>\";\n" +
            "private int x=1;\n" +
            "}\n";
        const string expected =
            "@code {\n" +
            "    private static string Html() => $@\"\n" +
            "<!doctype html>\n" +
            "<body>\n" +
            "  <p>@value</p>\n" +
            "</body>\";\n" +
            "    private int x = 1;\n" +
            "}\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void FormatsCollectionInitializerInsideCodeBlock()
    {
        const string input =
            "@code {\n" +
            "private List<int> X = new List<int>()\n" +
            "{\n" +
            "1,\n" +
            "2\n" +
            "};\n" +
            "}\n";
        const string expected =
            "@code {\n" +
            "    private List<int> X = new List<int>()\n" +
            "    {\n" +
            "        1,\n" +
            "        2\n" +
            "    };\n" +
            "}\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void KeepsUnbracedBodiesAndSwitchArmsIndented()
    {
        const string input =
            "@code {\n" +
            "    private void M()\n" +
            "    {\n" +
            "        if (_ok)\n" +
            "            _a = 1;\n" +
            "        else\n" +
            "            _b = 2;\n" +
            "    }\n" +
            "\n" +
            "    private string Label =>\n" +
            "        _state switch\n" +
            "    {\n" +
            "        State.A =>\n" +
            "            \"A\",\n" +
            "        _ =>\n" +
            "            \"B\"\n" +
            "    };\n" +
            "}\n";
        Assert.Equal(input, F(input));
        Assert.Equal(input, F(F(input)));
    }

    [Fact]
    public void FormatsCodeBlockWithRazorTemplate()
    {
        const string input =
            "@code {\n" +
            "private RenderFragment Content => @<div>\n" +
            "<span>x</span>\n" +
            "</div>;\n" +
            "}\n";
        const string expected =
            "@code {\n" +
            "    private RenderFragment Content => @<div>\n" +
            "        <span>x</span>\n" +
            "    </div>;\n" +
            "}\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void FormatsSelfClosingAndEmptyRazorTemplates()
    {
        const string input =
            "@code {\n" +
            "private RenderFragment Close => @<PageCloseButton Href=\"/modulos\" />;\n" +
            "private RenderFragment Empty => @<></>;\n" +
            "}\n";
        const string expected =
            "@code {\n" +
            "    private RenderFragment Close => @<PageCloseButton Href=\"/modulos\" />;\n" +
            "    private RenderFragment Empty => @<></>;\n" +
            "}\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void FormatsSeveralRazorTemplatesInOneBlock()
    {
        const string input =
            "@code {\n" +
            "private void M()\n" +
            "{\n" +
            "var header = new Header\n" +
            "{\n" +
            "Actions = @<CloseButton Href=\"/a\" />,\n" +
            "Footer = @<CloseButton Href=\"/b\" />\n" +
            "};\n" +
            "}\n" +
            "}\n";
        const string expected =
            "@code {\n" +
            "    private void M()\n" +
            "    {\n" +
            "        var header = new Header\n" +
            "        {\n" +
            "            Actions = @<CloseButton Href=\"/a\" />,\n" +
            "            Footer = @<CloseButton Href=\"/b\" />\n" +
            "        };\n" +
            "    }\n" +
            "}\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void FormatsMarkupAndRazorInsideCodeTemplate()
    {
        const string input =
            "@code {\n" +
            "private static RenderFragment Kpi(string valor) =>\n" +
            "@<div class=\"kpi\">\n" +
            "@if (valor is not null)\n" +
            "{\n" +
            "<span>@valor</span>\n" +
            "}\n" +
            "</div>;\n" +
            "}\n";
        const string expected =
            "@code {\n" +
            "    private static RenderFragment Kpi(string valor) =>\n" +
            "        @<div class=\"kpi\">\n" +
            "            @if (valor is not null)\n" +
            "            {\n" +
            "                <span>@valor</span>\n" +
            "            }\n" +
            "        </div>;\n" +
            "}\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void TemplateMarkerInsideCSharpStringIsNotATemplate()
    {
        const string input =
            "@code {\n" +
            "private const string Marker = \"@<not a template>\";\n" +
            "}\n";
        const string expected =
            "@code {\n" +
            "    private const string Marker = \"@<not a template>\";\n" +
            "}\n";
        Assert.Equal(expected, F(input));
    }

    [Fact]
    public void AmbiguousCodeTemplateFailsClosed()
    {
        const string input =
            "@code {\n" +
            "    private RenderFragment X => @<div>\n" +
            "        <span>x</span>\n" +
            "    ;\n" +
            "}\n";
        var result = Fmt.Format(input);
        Assert.False(result.Success);
        Assert.Equal(input, result.FormattedText);
        Assert.Contains(result.Diagnostics, d => d.Code == "RF027");
    }

    [Fact]
    public void CodeBlockWithOtherMarkupIsPreservedWithoutDiagnostic()
    {
        // A RenderFragment lambda with direct markup is not C#. A template in the
        // same block is clear, but the rest of the body still cannot be parsed.
        const string input =
            "@code {\n" +
            "private RenderFragment Content => __builder =>\n" +
            "{\n" +
            "    <div>@Title</div>;\n" +
            "};\n" +
            "\n" +
            "private static RenderFragment Kpi() => @<span>x</span>;\n" +
            "}\n";
        var result = Fmt.Format(input);
        Assert.True(result.Success, string.Join(", ", result.Diagnostics));
        Assert.Equal(input, result.FormattedText);
    }

    [Fact]
    public void FormatsMarkupInsideRazorTemplateBlock()
    {
        const string input =
            "@{\n" +
            "RenderFragment content = @<div>\n" +
            "<span class=\"x\"\n" +
            "    Title=\"y\">text</span>\n" +
            "</div>;\n" +
            "}\n";
        const string expected =
            "@{\n" +
            "    RenderFragment content = @<div>\n" +
            "        <span class=\"x\"\n" +
            "            Title=\"y\">text</span>\n" +
            "    </div>;\n" +
            "}\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void FormatsPureCSharpRazorCodeBlockWithRoslyn()
    {
        var input = "@{\nvar x=1;\nif(x>0){x++;}\n}\n<p>after</p>\n";
        var output = F(input);
        Assert.Contains("@{\n", output);
        Assert.Contains("    var x = 1;", output);
        Assert.Contains("    if (x > 0) { x++; }", output);
        Assert.Contains("\n}\n<p>after</p>\n", output);
        Assert.Equal(output, F(output));
    }

    [Fact]
    public void SplitCodeExpandsOneLineMethod()
    {
        const string input =
            "@code {\n" +
            "private void M(){var x=1;if(x>0){x++;}}\n" +
            "}\n";
        const string expected =
            "@code {\n" +
            "    private void M()\n" +
            "    {\n" +
            "        var x = 1;\n" +
            "        if (x > 0)\n" +
            "        {\n" +
            "            x++;\n" +
            "        }\n" +
            "    }\n" +
            "}\n";
        var options = new FormatterOptions { SplitCode = true };
        Assert.Equal(expected, F(input, options));
        Assert.Equal(expected, F(expected, options));
    }

    [Fact]
    public void SplitCodeExpandsPureCSharpRazorBlock()
    {
        const string input = "@{ var x=1; if(x>0){x++;} }\n";
        const string expected =
            "@{\n" +
            "    var x = 1;\n" +
            "    if (x > 0)\n" +
            "    {\n" +
            "        x++;\n" +
            "    }\n" +
            "}\n";
        var options = new FormatterOptions { SplitCode = true };
        Assert.Equal(expected, F(input, options));
        Assert.Equal(expected, F(expected, options));
    }

    [Fact]
    public void SplitCodePreservesMultilineStringContent()
    {
        const string input =
            "@code {\n" +
            "private static string Html() => $@\"\n" +
            "<!doctype html>\n" +
            "<body>\n" +
            "  <p>@value</p>\n" +
            "</body>\";\n" +
            "private int x=1;\n" +
            "}\n";
        const string expected =
            "@code {\n" +
            "    private static string Html() => $@\"\n" +
            "<!doctype html>\n" +
            "<body>\n" +
            "  <p>@value</p>\n" +
            "</body>\";\n" +
            "    private int x = 1;\n" +
            "}\n";
        var options = new FormatterOptions { SplitCode = true };
        Assert.Equal(expected, F(input, options));
        Assert.Equal(expected, F(expected, options));
    }

    [Fact]
    public void LeavesMixedRazorCodeBlockAlone()
    {
        const string input = "@{\nvar x=1;\n<p>@x</p>\n}\n";
        const string expected = "@{\n    var x=1;\n    <p>@x</p>\n}\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Theory]
    [InlineData("foreach (var i in items) {")]
    [InlineData("if (x == 0) {")]
    [InlineData("for (var i = 0; i < n; i++) {")]
    [InlineData("while (more) {")]
    [InlineData("using (var s = Open()) {")]
    [InlineData("lock (gate) {")]
    public void IndentsSameLineCSharpBraceInMixedCodeBlock(string header)
    {
        string input = "@{\nvar x = 1;\n<p>@x</p>\n" + header + "\n<span>@x</span>\n}\n}\n";
        string expected =
            "@{\n" +
            "    var x = 1;\n" +
            "    <p>@x</p>\n" +
            "    " + header + "\n" +
            "        <span>@x</span>\n" +
            "    }\n" +
            "}\n";
        var result = Fmt.Format(input);
        Assert.True(result.Success, string.Join(", ", result.Diagnostics));
        Assert.Equal(expected, result.FormattedText);
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void IndentsDoWhileInMixedCodeBlock()
    {
        const string input = "@{\n<p>start</p>\ndo {\n<span>x</span>\n} while (next());\n}\n";
        const string expected =
            "@{\n" +
            "    <p>start</p>\n" +
            "    do {\n" +
            "        <span>x</span>\n" +
            "    } while (next());\n" +
            "}\n";
        var result = Fmt.Format(input);
        Assert.True(result.Success, string.Join(", ", result.Diagnostics));
        Assert.Equal(expected, result.FormattedText);
    }

    [Fact]
    public void StillRejectsUnmatchedBraceAfterPlainText()
    {
        // "for all {" is not a C# header, so its brace does not open a block and
        // the extra closing brace is still reported.
        var result = Fmt.Format("@if (a) {\n<p>\nfor all {\n</p>\n}\n}\n");
        Assert.False(result.Success);
        Assert.Contains(result.Diagnostics, d => d.Code == "RF022");
    }

    [Fact]
    public void NestsSvgAndMathMlElements()
    {
        const string input =
            "<svg>\n<defs>\n<linearGradient id=\"g1\">\n<stop offset=\"0\" />\n</linearGradient>\n" +
            "<filter id=\"f\">\n<feGaussianBlur stdDeviation=\"2\" />\n</filter>\n</defs>\n" +
            "<g>\n<circle r=\"4\"/>\n<path d=\"M0 0\"></path>\n</g>\n</svg>\n" +
            "<math>\n<mrow>\n<mi>x</mi>\n</mrow>\n</math>\n";
        const string expected =
            "<svg>\n" +
            "    <defs>\n" +
            "        <linearGradient id=\"g1\">\n" +
            "            <stop offset=\"0\" />\n" +
            "        </linearGradient>\n" +
            "        <filter id=\"f\">\n" +
            "            <feGaussianBlur stdDeviation=\"2\" />\n" +
            "        </filter>\n" +
            "    </defs>\n" +
            "    <g>\n" +
            "        <circle r=\"4\"/>\n" +
            "        <path d=\"M0 0\"></path>\n" +
            "    </g>\n" +
            "</svg>\n" +
            "<math>\n" +
            "    <mrow>\n" +
            "        <mi>x</mi>\n" +
            "    </mrow>\n" +
            "</math>\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void FormatsCodeBlockWithTabsAtOneLevel()
    {
        var output = F("@code {\nprivate bool active=true;\n}\n", new FormatterOptions { UseTabs = true });
        Assert.Contains("\n\tprivate bool active = true;\n", output);
        Assert.DoesNotContain("\n\t\tprivate", output);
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
    public void ExpandsAndFormatsInlineCodeBlock()
    {
        const string input = "@code { private int x=1; }\n";
        const string expected = "@code {\n    private int x = 1;\n}\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void ExpandsInlineCodeBlockInsideMarkup()
    {
        const string input = "<div>\n@code { private int x=1; }\n</div>\n";
        const string expected = "<div>\n    @code {\n        private int x = 1;\n    }\n</div>\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void FormatsContentAfterTheOpeningBrace()
    {
        const string input = "@code { private int x=1;\nprivate int y=2;\n}\n";
        const string expected = "@code {\n    private int x = 1;\n    private int y = 2;\n}\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void ExpandsInlineFunctionsBlock()
    {
        const string input = "@functions { void M(){ } }\n";
        const string expected = "@functions {\n    void M() { }\n}\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void TreatsRazorLineTransitionAsLiteralText()
    {
        const string input = "<div>\n@:hello <div>\n<p>after</p>\n</div>\n";
        const string expected = "<div>\n    @:hello <div>\n    <p>after</p>\n</div>\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void RazorLineTransitionDoesNotCloseABlock()
    {
        const string input = "@if (ok)\n{\n@:}\n<p>x</p>\n}\n";
        const string expected = "@if (ok)\n{\n    @:}\n    <p>x</p>\n}\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void ExpandsInlinePureCSharpRazorBlock()
    {
        const string input = "<div>\n@{ var s = \"<div>\"; }\n<p>after</p>\n</div>\n";
        const string expected = "<div>\n    @{\n        var s = \"<div>\";\n    }\n    <p>after</p>\n</div>\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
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
    public void PreservesRawElementContentWhenTagDoesNotStartLine()
    {
        const string input = "<div><pre>\n    keep   me\n</pre></div>\n<p>after</p>\n";
        Assert.Equal(input, F(input));
        Assert.Equal(input, F(F(input)));
    }

    [Fact]
    public void DoesNotDiscoverCodeBlockInsideRawElement()
    {
        const string input = "<div>\n<pre>\n@{\n}\n</pre>\n</div>\n";
        const string expected = "<div>\n    <pre>\n@{\n}\n</pre>\n</div>\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void ClosesRawElementOnALineWithContent()
    {
        const string input =
            "<div>\n" +
            "@if (ok)\n" +
            "{\n" +
            "<pre>  keep\n" +
            "    this  </pre>\n" +
            "<p>after</p>\n" +
            "}\n" +
            "</div>\n";
        const string expected =
            "<div>\n" +
            "    @if (ok)\n" +
            "    {\n" +
            "        <pre>  keep\n" +
            "    this  </pre>\n" +
            "        <p>after</p>\n" +
            "    }\n" +
            "</div>\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
    }

    [Fact]
    public void MultilineAttributeExpressionIgnoresArrowsAndStrings()
    {
        const string input =
            "<div>\n" +
            "<FluentButton OnClick=\"@Foo(\n" +
            "    x => \"<span>\"\n" +
            ")\">\n" +
            "Go\n" +
            "</FluentButton>\n" +
            "<span>after</span>\n" +
            "</div>\n";
        const string expected =
            "<div>\n" +
            "    <FluentButton OnClick=\"@Foo(\n" +
            "        x => \"<span>\"\n" +
            "        )\">\n" +
            "        Go\n" +
            "    </FluentButton>\n" +
            "    <span>after</span>\n" +
            "</div>\n";
        Assert.Equal(expected, F(input));
        Assert.Equal(expected, F(expected));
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
