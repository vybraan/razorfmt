namespace RazorFmt.Cli;

internal static class ProjectFiles
{
    private static readonly HashSet<string> SkipDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git", ".vs", ".idea", "bin", "obj", "node_modules"
    };

    private static readonly string[] GeneratedSuffixes =
    {
        ".g.razor", ".generated.razor", ".g.cshtml", ".generated.cshtml",
    };

    public static bool IsRazorFile(string path)
    {
        string name = Path.GetFileName(path);
        if (!name.EndsWith(".razor", StringComparison.OrdinalIgnoreCase) &&
            !name.EndsWith(".cshtml", StringComparison.OrdinalIgnoreCase))
            return false;

        foreach (var suffix in GeneratedSuffixes)
            if (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                return false;

        return true;
    }

    public static IEnumerable<string> Discover(string path)
    {
        if (File.Exists(path))
        {
            yield return path;
            yield break;
        }

        if (!Directory.Exists(path)) throw new FileNotFoundException("No such file or directory", path);
        var dirs = new Stack<string>();
        dirs.Push(path);
        while (dirs.Count != 0)
        {
            var dir = dirs.Pop();
            // Reparse points include symlinks and junctions. Never follow them while recursing.
            foreach (var subdir in Directory.EnumerateDirectories(dir).Order(StringComparer.Ordinal))
            {
                if (!SkipDirectories.Contains(Path.GetFileName(subdir)) &&
                    !File.GetAttributes(subdir).HasFlag(FileAttributes.ReparsePoint))
                    dirs.Push(subdir);
            }
            foreach (var file in Directory.EnumerateFiles(dir).Order(StringComparer.Ordinal))
            {
                if (IsRazorFile(file) &&
                    !File.GetAttributes(file).HasFlag(FileAttributes.ReparsePoint))
                    yield return file;
            }
        }
    }
}
