using RazorFmt.Cli;

namespace RazorFmt.Core.Tests;

public class CliOptionsTests
{
    [Fact]
    public void DirectoryDiscoverySkipsBuildGeneratedAndOtherFiles()
    {
        using var fixture = new TempTree();
        fixture.Write("Pages/Index.razor", "<p>x</p>");
        fixture.Write("Pages/Index.g.razor", "generated");
        fixture.Write("Pages/Index.generated.razor", "generated");
        fixture.Write("Pages/Index.cshtml", "<p>y</p>");
        fixture.Write("Pages/Index.g.cshtml", "generated");
        fixture.Write("Pages/Index.generated.cshtml", "generated");
        fixture.Write("obj/Generated.razor", "generated");
        fixture.Write("bin/Generated.razor", "generated");
        fixture.Write("node_modules/Generated.razor", "generated");

        var files = ProjectFiles.Discover(fixture.Root).ToList();
        Assert.Equal(2, files.Count);
        Assert.Contains(files, f => Path.GetFileName(f) == "Index.razor");
        Assert.Contains(files, f => Path.GetFileName(f) == "Index.cshtml");
    }

    [Fact]
    public void EditorConfigInheritsAndOverridesBySection()
    {
        using var fixture = new TempTree();
        fixture.Write(".editorconfig", "root = true\n[*.razor]\nindent_style = space\nindent_size = 2\nend_of_line = crlf\n");
        fixture.Write("Pages/.editorconfig", "[**/*.razor]\nindent_size = 3\n");
        var nested = fixture.Write("Pages/Sub/View.razor", "<p>x</p>");

        var options = EditorConfig.ForFile(nested, "<p>x</p>");
        Assert.Equal(3, options.IndentSize);
        Assert.False(options.UseTabs);
        Assert.Equal("\r\n", options.NewLine);
    }

    [Fact]
    public void EditorConfigReadsFormatterOptions()
    {
        using var fixture = new TempTree();
        fixture.Write(".editorconfig", "root = true\n[*.razor]\nmax_line_length = 80\nrazorfmt_split_tags = true\nrazorfmt_wrap_attributes = true\nrazorfmt_split_code = true\n[*.cshtml]\nmax_line_length = off\n");
        var razor = fixture.Write("Page.razor", "<p>x</p>");
        var cshtml = fixture.Write("Page.cshtml", "<p>x</p>");

        var options = EditorConfig.ForFile(razor, "<p>x</p>");
        Assert.Equal(80, options.MaxLineLength);
        Assert.True(options.SplitTags);
        Assert.True(options.WrapAttributes);
        Assert.True(options.SplitCode);

        var off = EditorConfig.ForFile(cshtml, "<p>x</p>");
        Assert.Equal(int.MaxValue, off.MaxLineLength);
        Assert.False(off.SplitTags);
        Assert.False(off.WrapAttributes);
        Assert.False(off.SplitCode);
    }

    [Fact]
    public void EditorConfigDoesNotApplyCSharpSectionsToRazor()
    {
        using var fixture = new TempTree();
        fixture.Write(".editorconfig", "root=true\n[*.cs]\nindent_size=8\n[*.razor]\nindent_style=tab\ntab_width=2\nindent_size=tab\n");
        var path = fixture.Write("Page.razor", "<p>x</p>");
        var options = EditorConfig.ForFile(path, "<p>x</p>");
        Assert.Equal(2, options.IndentSize);
        Assert.True(options.UseTabs);
    }

    [Fact]
    public void EditorConfigKeepsTheFilesLineEndingsWhenEndOfLineIsUnset()
    {
        using var fixture = new TempTree();
        var crlf = fixture.Write("Crlf.razor", "<p>x</p>\r\n");
        var lf = fixture.Write("Lf.razor", "<p>x</p>\n");

        Assert.Equal("\r\n", EditorConfig.ForFile(crlf, File.ReadAllText(crlf)).NewLine);
        Assert.Equal("\n", EditorConfig.ForFile(lf, File.ReadAllText(lf)).NewLine);
    }

    [Fact]
    public void EditorConfigEndOfLineOverridesTheFile()
    {
        using var fixture = new TempTree();
        fixture.Write(".editorconfig", "root = true\n[*.razor]\nend_of_line = lf\n");
        var path = fixture.Write("Page.razor", "<p>x</p>\r\n");

        Assert.Equal("\n", EditorConfig.ForFile(path, File.ReadAllText(path)).NewLine);
    }

    private sealed class TempTree : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "razorfmt-tests-" + Guid.NewGuid().ToString("N"));

        public string Write(string relative, string contents)
        {
            var path = Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, contents);
            return path;
        }

        public void Dispose() => Directory.Delete(Root, recursive: true);
    }
}
