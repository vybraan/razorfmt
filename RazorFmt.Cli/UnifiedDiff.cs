namespace RazorFmt.Cli;

/// <summary>
/// Small line-based unified diff used by <c>--diff</c>. It keeps the output
/// readable without taking a diff dependency; very large changed regions fall
/// back to a full replacement hunk.
/// </summary>
internal static class UnifiedDiff
{
    private const int ContextLines = 3;
    private const long MaxLcsCells = 4_000_000;

    public static string Create(string oldText, string newText, string oldName, string newName)
    {
        string[] oldLines = SplitLines(oldText);
        string[] newLines = SplitLines(newText);
        if (oldLines.AsSpan().SequenceEqual(newLines))
            return "";

        int prefix = 0;
        while (prefix < oldLines.Length && prefix < newLines.Length &&
               oldLines[prefix] == newLines[prefix])
            prefix++;

        int suffix = 0;
        while (suffix < oldLines.Length - prefix && suffix < newLines.Length - prefix &&
               oldLines[^(suffix + 1)] == newLines[^(suffix + 1)])
            suffix++;

        string[] oldMiddle = oldLines[prefix..^suffix];
        string[] newMiddle = newLines[prefix..^suffix];
        var ops = new List<(char Kind, string Line)>(oldLines.Length + newLines.Length);

        for (int i = 0; i < prefix; i++) ops.Add((' ', oldLines[i]));
        AddMiddle(oldMiddle, newMiddle, ops);
        for (int i = 0; i < suffix; i++) ops.Add((' ', oldLines[oldLines.Length - suffix + i]));

        return Write(ops, oldName, newName);
    }

    private static void AddMiddle(string[] oldLines, string[] newLines, List<(char, string)> ops)
    {
        if ((long)oldLines.Length * newLines.Length > MaxLcsCells)
        {
            foreach (string line in oldLines) ops.Add(('-', line));
            foreach (string line in newLines) ops.Add(('+', line));
            return;
        }

        int n = oldLines.Length, m = newLines.Length;
        var lcs = new int[n + 1, m + 1];
        for (int i = n - 1; i >= 0; i--)
        {
            for (int j = m - 1; j >= 0; j--)
            {
                lcs[i, j] = oldLines[i] == newLines[j]
                    ? lcs[i + 1, j + 1] + 1
                    : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
            }
        }

        int x = 0, y = 0;
        while (x < n && y < m)
        {
            if (oldLines[x] == newLines[y])
            {
                ops.Add((' ', oldLines[x]));
                x++;
                y++;
            }
            else if (lcs[x + 1, y] >= lcs[x, y + 1])
            {
                ops.Add(('-', oldLines[x]));
                x++;
            }
            else
            {
                ops.Add(('+', newLines[y]));
                y++;
            }
        }

        while (x < n) ops.Add(('-', oldLines[x++]));
        while (y < m) ops.Add(('+', newLines[y++]));
    }

    private static string Write(List<(char Kind, string Line)> ops, string oldName, string newName)
    {
        var changed = new List<int>();
        for (int i = 0; i < ops.Count; i++)
            if (ops[i].Kind != ' ') changed.Add(i);
        if (changed.Count == 0) return "";

        var output = new System.Text.StringBuilder();
        output.Append("--- ").Append(oldName).Append('\n');
        output.Append("+++ ").Append(newName).Append('\n');

        int oldLine = 1, newLine = 1;
        int next = 0;
        while (next < changed.Count)
        {
            int start = Math.Max(0, changed[next] - ContextLines);
            int end = Math.Min(ops.Count - 1, changed[next] + ContextLines);
            int last = next + 1;
            while (last < changed.Count && changed[last] - ContextLines <= end + 1)
            {
                end = Math.Min(ops.Count - 1, changed[last] + ContextLines);
                last++;
            }

            while (oldLine + newLine - 2 < start)
            {
                char kind = ops[oldLine + newLine - 2].Kind;
                if (kind != '+') oldLine++;
                if (kind != '-') newLine++;
            }

            int oldCount = 0, newCount = 0;
            for (int i = start; i <= end; i++)
            {
                if (ops[i].Kind != '+') oldCount++;
                if (ops[i].Kind != '-') newCount++;
            }

            int oldStart = oldCount == 0 ? oldLine - 1 : oldLine;
            int newStart = newCount == 0 ? newLine - 1 : newLine;
            output.Append("@@ -").Append(oldStart).Append(',').Append(oldCount)
                  .Append(" +").Append(newStart).Append(',').Append(newCount)
                  .Append(" @@\n");

            for (int i = start; i <= end; i++)
            {
                var (kind, line) = ops[i];
                output.Append(kind).Append(line).Append('\n');
                if (kind != '+') oldLine++;
                if (kind != '-') newLine++;
            }

            next = last;
        }

        return output.ToString();
    }

    private static string[] SplitLines(string text)
    {
        string[] lines = text.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');
        if (lines.Length > 0 && lines[^1].Length == 0)
            return lines[..^1];
        return lines;
    }
}
