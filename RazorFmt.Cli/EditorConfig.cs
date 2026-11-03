using System.Text.RegularExpressions;
using RazorFmt.Core;

namespace RazorFmt.Cli;

// A deliberately small .editorconfig reader: indent_style, indent_size,
// tab_width, end_of_line, and simple *, ?, ** section globs.
internal static class EditorConfig
{
    public static FormatterOptions ForFile(string path, string text)
    {
        var configs = new List<string>();
        for (string? dir = Path.GetDirectoryName(Path.GetFullPath(path)); dir is not null; dir = Path.GetDirectoryName(dir))
        {
            string config = Path.Combine(dir, ".editorconfig");
            if (!File.Exists(config)) continue;
            configs.Add(config);
            if (File.ReadLines(config).Any(line => line.Trim().Equals("root = true", StringComparison.OrdinalIgnoreCase) ||
                                                   line.Trim().Equals("root=true", StringComparison.OrdinalIgnoreCase))) break;
        }

        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var config in configs.AsEnumerable().Reverse())
        {
            bool matches = true; // properties outside sections apply to all files
            foreach (string raw in File.ReadLines(config))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] is '#' or ';') continue;
                if (line.StartsWith('[') && line.EndsWith(']'))
                {
                    string pattern = line[1..^1];
                    string relative = Path.GetRelativePath(Path.GetDirectoryName(config)!, path).Replace('\\', '/');
                    matches = Matches(pattern, relative);
                    continue;
                }
                if (!matches) continue;
                int equals = line.IndexOf('=');
                if (equals < 0) continue;
                string key = line[..equals].Trim();
                string value = line[(equals + 1)..].Trim().ToLowerInvariant();
                if (value == "unset") values.Remove(key);
                else values[key] = value;
            }
        }

        int size = ParsePositive(values, "indent_size", 4);
        if (values.TryGetValue("indent_size", out var sizeValue) && sizeValue == "tab")
            size = ParsePositive(values, "tab_width", 4);
        bool tabs = values.TryGetValue("indent_style", out var style) && style == "tab";
        string newLine = values.TryGetValue("end_of_line", out var eol)
            ? eol switch
            {
                "crlf" => "\r\n",
                "cr" => "\r",
                "lf" => "\n",
                _ => SourceText.DetectNewLine(text),
            }
            : SourceText.DetectNewLine(text);
        return new FormatterOptions
        {
            IndentSize = size,
            UseTabs = tabs,
            NewLine = newLine,
            MaxLineLength = ParseMaxLineLength(values, 120),
            SplitTags = ParseBool(values, "razorfmt_split_tags", false),
            WrapAttributes = ParseBool(values, "razorfmt_wrap_attributes", false),
            SplitCode = ParseBool(values, "razorfmt_split_code", false),
        };
    }

    private static int ParsePositive(Dictionary<string, string> values, string key, int fallback) =>
        values.TryGetValue(key, out var value) && int.TryParse(value, out int n) && n > 0 ? n : fallback;

    private static int ParseMaxLineLength(Dictionary<string, string> values, int fallback)
    {
        if (!values.TryGetValue("max_line_length", out var value)) return fallback;
        if (value.Equals("off", StringComparison.OrdinalIgnoreCase)) return int.MaxValue;
        return int.TryParse(value, out int n) && n > 0 ? n : fallback;
    }

    private static bool ParseBool(Dictionary<string, string> values, string key, bool fallback) =>
        values.TryGetValue(key, out var value) && bool.TryParse(value, out bool result)
            ? result
            : fallback;

    private static bool Matches(string pattern, string relative)
    {
        // Reject extended glob syntax rather than accidentally treating it as a literal.
        if (pattern.IndexOfAny(['{', '}', '[', ']']) >= 0) return false;
        string target = pattern.Contains('/') ? relative : Path.GetFileName(relative);
        var expression = new System.Text.StringBuilder("^");
        for (int i = 0; i < pattern.Length; i++)
        {
            if (pattern[i] == '*' && i + 1 < pattern.Length && pattern[i + 1] == '*')
            {
                i++;
                if (i + 1 < pattern.Length && pattern[i + 1] == '/') { i++; expression.Append("(?:.*/)?"); }
                else expression.Append(".*");
            }
            else if (pattern[i] == '*') expression.Append("[^/]*");
            else if (pattern[i] == '?') expression.Append("[^/]");
            else expression.Append(Regex.Escape(pattern[i].ToString()));
        }
        expression.Append('$');
        return Regex.IsMatch(target, expression.ToString(), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    }
}
