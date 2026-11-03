using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace RazorFmt.Core.Formatting;

/// <summary>
/// Formats the C# payload of the common single-line Razor directives. Each
/// directive is parsed in a synthetic context; the result is only used when it
/// differs from the payload by whitespace alone.
/// </summary>
internal static class RazorDirectives
{
    private static readonly string[] Keywords =
    [
        "@attribute", "@implements", "@inherits", "@typeparam",
    ];

    public static string? Format(string line, CSharpBlockFormatter formatter, FormatterOptions options)
    {
        string trimmed = line.TrimStart();
        if (trimmed.Contains("//", StringComparison.Ordinal) ||
            trimmed.Contains("/*", StringComparison.Ordinal))
            return null;

        string? keyword = null;
        foreach (string candidate in Keywords)
        {
            if (!trimmed.StartsWith(candidate, StringComparison.Ordinal)) continue;
            if (trimmed.Length > candidate.Length &&
                !char.IsWhiteSpace(trimmed[candidate.Length]) &&
                trimmed[candidate.Length] != '[')
                continue;
            keyword = candidate;
            break;
        }

        if (keyword is null) return null;
        string payload = trimmed[keyword.Length..].Trim();
        if (payload.Length == 0) return null;

        string? formatted = keyword switch
        {
            "@attribute" => FormatAttribute(payload, formatter, options),
            "@implements" or "@inherits" => FormatBaseList(payload, formatter, options),
            "@typeparam" => FormatTypeParameter(payload, formatter, options),
            _ => null,
        };

        if (formatted is null || Strip(formatted) != Strip(payload)) return null;
        string indent = line[..(line.Length - trimmed.Length)];
        return $"{indent}{keyword} {formatted}";
    }

    private static string? FormatAttribute(
        string payload,
        CSharpBlockFormatter formatter,
        FormatterOptions options)
    {
        var tree = CSharpSyntaxTree.ParseText(
            $"class __RazorDirective {{ {payload} void __M() {{ }} }}");
        if (tree.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error)) return null;

        var lists = tree.GetRoot().DescendantNodes().OfType<AttributeListSyntax>().ToList();
        return lists.Count == 1 ? formatter.FormatNode(lists[0], options) : null;
    }

    private static string? FormatBaseList(
        string payload,
        CSharpBlockFormatter formatter,
        FormatterOptions options)
    {
        var tree = CSharpSyntaxTree.ParseText($"class __RazorDirective : {payload} {{ }}");
        if (tree.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error)) return null;

        var baseList = tree.GetRoot().DescendantNodes().OfType<BaseListSyntax>().FirstOrDefault();
        if (baseList is null) return null;

        string formatted = formatter.FormatNode(baseList, options) ?? "";
        return formatted.StartsWith(':') ? formatted[1..].Trim() : null;
    }

    private static string? FormatTypeParameter(
        string payload,
        CSharpBlockFormatter formatter,
        FormatterOptions options)
    {
        int colon = TopLevelColon(payload);
        string name = (colon < 0 ? payload : payload[..colon]).Trim();
        string constraints = colon < 0 ? "" : payload[(colon + 1)..].Trim();
        if (!IsIdentifier(name)) return null;

        string source = constraints.Length == 0
            ? $"class __RazorDirective<{name}> {{ }}"
            : $"class __RazorDirective<{name}> where {name} : {constraints} {{ }}";

        var tree = CSharpSyntaxTree.ParseText(source);
        if (tree.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error)) return null;

        var typeParameter = tree.GetRoot().DescendantNodes().OfType<TypeParameterSyntax>().FirstOrDefault();
        if (typeParameter is null) return null;
        string formattedName = formatter.FormatNode(typeParameter, options) ?? name;

        if (constraints.Length == 0) return formattedName;

        var clause = tree.GetRoot().DescendantNodes().OfType<TypeParameterConstraintClauseSyntax>().FirstOrDefault();
        if (clause is null) return null;
        string formattedClause = formatter.FormatNode(clause, options) ?? "";
        int colonAt = formattedClause.IndexOf(':');
        return colonAt < 0 ? null : $"{formattedName} : {formattedClause[(colonAt + 1)..].Trim()}";
    }

    private static int TopLevelColon(string text)
    {
        int angle = 0, paren = 0, bracket = 0;
        for (int i = 0; i < text.Length; i++)
        {
            switch (text[i])
            {
                case '<': angle++; break;
                case '>': if (angle > 0) angle--; break;
                case '(': paren++; break;
                case ')': if (paren > 0) paren--; break;
                case '[': bracket++; break;
                case ']': if (bracket > 0) bracket--; break;
                case ':' when angle == 0 && paren == 0 && bracket == 0: return i;
            }
        }
        return -1;
    }

    private static bool IsIdentifier(string value)
    {
        if (value.Length == 0 || (!char.IsLetter(value[0]) && value[0] != '_')) return false;
        return value.All(c => char.IsLetterOrDigit(c) || c == '_');
    }

    private static string Strip(string value) =>
        new(value.Where(c => !char.IsWhiteSpace(c)).ToArray());
}
