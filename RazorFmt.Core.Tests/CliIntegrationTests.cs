using System.Diagnostics;
using System.Text;

namespace RazorFmt.Core.Tests;

public class CliIntegrationTests
{
    [Fact]
    public void DirectoryCheckWriteAndCheckAgainRespectEditorConfigAndExclusions()
    {
        string root = NewDirectory();
        try
        {
            File.WriteAllText(Path.Combine(root, ".editorconfig"), "root = true\n[*.razor]\nindent_size = 2\nend_of_line = crlf\n");
            string page = Write(root, "Pages/Index.razor", "<div>\n<p>x</p>\n</div>\n");
            Write(root, "obj/Bad.razor", "</broken>\n");

            var before = Run("--check", root);
            Assert.Equal(1, before.ExitCode);
            Assert.Contains("would reformat", before.Stdout);
            Assert.Empty(before.Stderr);

            var write = Run("--write", root);
            Assert.Equal(0, write.ExitCode);
            Assert.Equal("<div>\r\n  <p>x</p>\r\n</div>\r\n", File.ReadAllText(page));

            var after = Run("--check", root);
            Assert.Equal(0, after.ExitCode);
            Assert.Empty(after.Stdout);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void MalformedFileIsNotWrittenAndExitsThree()
    {
        string root = NewDirectory();
        try
        {
            const string original = "<div>\n<span>broken\n</div>\n";
            string file = Write(root, "Broken.razor", original);
            var result = Run("--write", file);
            Assert.Equal(3, result.ExitCode);
            Assert.Equal(original, File.ReadAllText(file));
            Assert.Empty(result.Stdout);
            Assert.Contains("RF020", result.Stderr);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void StdinFailureDoesNotPrintSourceAndUsageErrorsExitTwo()
    {
        var bad = RunWithInput("</div>\n");
        Assert.Equal(3, bad.ExitCode);
        Assert.Empty(bad.Stdout);
        Assert.Contains("RF020", bad.Stderr);

        Assert.Equal(2, Run("--write", "--check").ExitCode);
        Assert.Equal(2, Run("--unknown").ExitCode);
    }

    [Fact]
    public void FormatsCshtmlFile()
    {
        string root = NewDirectory();
        try
        {
            const string source = "<div>\n<p>@Model.Name</p>\n</div>\n";
            const string expected = "<div>\n    <p>@Model.Name</p>\n</div>\n";
            string file = Write(root, "Index.cshtml", source);
            var result = Run("--write", file);
            Assert.Equal(0, result.ExitCode);
            Assert.Equal(expected, File.ReadAllText(file));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void SplitTagsOptionBreaksAdjacentComponents()
    {
        string root = NewDirectory();
        try
        {
            const string source = "<div><span>x</span><FluentButton>Go</FluentButton></div>\n";
            const string expected =
                "<div>\n" +
                "    <span>x</span>\n" +
                "    <FluentButton>Go</FluentButton>\n" +
                "</div>\n";
            string file = Write(root, "Page.razor", source);
            var result = Run("--write", "--split-tags", file);
            Assert.Equal(0, result.ExitCode);
            Assert.Equal(expected, File.ReadAllText(file));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void WrapAttributesOptionWrapsLongTags()
    {
        string root = NewDirectory();
        try
        {
            const string source =
                "<FluentButton Appearance=\"ButtonAppearance.Primary\" Disabled=\"@_busy\" OnClick=\"SaveAsync\" />\n";
            const string expected =
                "<FluentButton Appearance=\"ButtonAppearance.Primary\"\n" +
                "    Disabled=\"@_busy\"\n" +
                "    OnClick=\"SaveAsync\" />\n";
            string file = Write(root, "Page.razor", source);
            var result = Run("--write", "--wrap-attributes", "--max-line-length", "40", file);
            Assert.Equal(0, result.ExitCode);
            Assert.Equal(expected, File.ReadAllText(file));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void SplitCodeOptionExpandsOneLineMethod()
    {
        string root = NewDirectory();
        try
        {
            const string source = "@code {\nprivate void M(){var x=1;}\n}\n";
            const string expected =
                "@code {\n" +
                "    private void M()\n" +
                "    {\n" +
                "        var x = 1;\n" +
                "    }\n" +
                "}\n";
            string file = Write(root, "Page.razor", source);
            var result = Run("--write", "--split-code", file);
            Assert.Equal(0, result.ExitCode);
            Assert.Equal(expected, File.ReadAllText(file));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void DiffPrintsChangesAndLeavesTheFileUntouched()
    {
        string root = NewDirectory();
        try
        {
            const string source = "<div>\n<p>x</p>\n</div>\n";
            string file = Write(root, "Page.razor", source);
            var result = Run("--diff", file);
            Assert.Equal(1, result.ExitCode);
            Assert.Contains("-<p>x</p>", result.Stdout);
            Assert.Contains("+    <p>x</p>", result.Stdout);
            Assert.Equal(source, File.ReadAllText(file));

            var clean = Run("--diff", file);
            Assert.Equal(1, clean.ExitCode);

            var write = Run("--write", file);
            Assert.Equal(0, write.ExitCode);
            var after = Run("--diff", file);
            Assert.Equal(0, after.ExitCode);
            Assert.Empty(after.Stdout);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void DiffAndWriteCannotBeCombined()
    {
        Assert.Equal(2, Run("--diff", "--write").ExitCode);
    }

    [Fact]
    public void EditorConfigControlsTagSplittingAndCliCanOverrideIt()
    {
        string root = NewDirectory();
        try
        {
            Write(root, ".editorconfig", "root = true\n[*.razor]\nrazorfmt_split_tags = true\n");
            const string source = "<div><span>x</span><FluentButton>Go</FluentButton></div>\n";
            string file = Write(root, "Page.razor", source);

            var off = Run("--write", "--no-split-tags", file);
            Assert.Equal(0, off.ExitCode);
            Assert.Equal(source, File.ReadAllText(file));

            var on = Run("--write", file);
            Assert.Equal(0, on.ExitCode);
            const string expected =
                "<div>\n" +
                "    <span>x</span>\n" +
                "    <FluentButton>Go</FluentButton>\n" +
                "</div>\n";
            Assert.Equal(expected, File.ReadAllText(file));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void WriteLeavesNoTemporaryFiles()
    {
        string root = NewDirectory();
        try
        {
            string file = Write(root, "Page.razor", "<div>\n<p>x</p>\n</div>\n");
            var result = Run("--write", file);
            Assert.Equal(0, result.ExitCode);
            Assert.Equal([file], Directory.GetFiles(root));
            Assert.Empty(Directory.GetFiles(root, "*.tmp"));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void FailedWriteLeavesOriginalUntouched()
    {
        if (!OperatingSystem.IsWindows()) return;

        string root = NewDirectory();
        try
        {
            const string source = "<div>\n<p>x</p>\n</div>\n";
            string file = Write(root, "Page.razor", source);
            using (var locked = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var result = Run("--write", file);
                Assert.NotEqual(0, result.ExitCode);
            }

            Assert.Equal(source, File.ReadAllText(file));
            Assert.Empty(Directory.GetFiles(root, "*.tmp"));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void WritePreservesBomAndTheFilesLineEndings()
    {
        string root = NewDirectory();
        try
        {
            const string crlf = "<div>\r\n<p>@(a+b)</p>\r\n</div>\r\n";
            byte[] source = [0xEF, 0xBB, 0xBF, .. new UTF8Encoding(false).GetBytes(crlf)];
            string file = Path.Combine(root, "Page.razor");
            File.WriteAllBytes(file, source);

            var run = Run("--write", file);
            Assert.Equal(0, run.ExitCode);

            byte[] bytes = File.ReadAllBytes(file);
            Assert.Equal(source[..3], bytes[..3]);
            Assert.Equal(
                "<div>\r\n    <p>@(a + b)</p>\r\n</div>\r\n",
                new UTF8Encoding(false).GetString(bytes[3..]));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void InvalidTextIsNotRewritten()
    {
        string root = NewDirectory();
        try
        {
            byte[] source = [0xC3, 0x28, 0x0A];
            string file = Path.Combine(root, "Broken.razor");
            File.WriteAllBytes(file, source);

            var run = Run("--write", file);
            Assert.Equal(3, run.ExitCode);
            Assert.Equal(source, File.ReadAllBytes(file));
            Assert.Contains("UTF-8", run.Stderr);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void StdinPreservesBomAndCrlf()
    {
        const string crlf = "<div>\r\n<p>@(a+b)</p>\r\n</div>\r\n";
        byte[] source = [0xEF, 0xBB, 0xBF, .. new UTF8Encoding(false).GetBytes(crlf)];

        var run = RunRaw(source);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal(source[..3], run.Stdout[..3]);
        Assert.Equal(
            "<div>\r\n    <p>@(a + b)</p>\r\n</div>\r\n",
            new UTF8Encoding(false).GetString(run.Stdout[3..]));

        Assert.Equal(1, RunRaw(source, "--check").ExitCode);
    }

    private static string NewDirectory()
    {
        string path = Path.Combine(Path.GetTempPath(), "razorfmt-cli-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static string Write(string root, string relative, string contents)
    {
        string path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, contents);
        return path;
    }

    private static (int ExitCode, string Stdout, string Stderr) Run(params string[] arguments) =>
        RunWithInput(null, arguments);

    private static (int ExitCode, string Stdout, string Stderr) RunWithInput(string? input, params string[] arguments)
    {
        var start = Start(arguments);
        using var process = Process.Start(start)!;
        if (input is not null) process.StandardInput.Write(input);
        process.StandardInput.Close();
        string stdout = process.StandardOutput.ReadToEnd();
        string stderr = process.StandardError.ReadToEnd();
        Assert.True(process.WaitForExit(30_000), "CLI did not exit within 30 seconds");
        return (process.ExitCode, stdout, stderr);
    }

    private static (int ExitCode, byte[] Stdout, string Stderr) RunRaw(byte[] input, params string[] arguments)
    {
        var start = Start(arguments);
        using var process = Process.Start(start)!;
        process.StandardInput.BaseStream.Write(input);
        process.StandardInput.Close();
        using var stdout = new MemoryStream();
        process.StandardOutput.BaseStream.CopyTo(stdout);
        string stderr = process.StandardError.ReadToEnd();
        Assert.True(process.WaitForExit(30_000), "CLI did not exit within 30 seconds");
        return (process.ExitCode, stdout.ToArray(), stderr);
    }

    private static ProcessStartInfo Start(string[] arguments)
    {
        // ProjectReference builds the CLI alongside this test assembly. Run the
        // executable from its own output folder so its runtimeconfig is present.
        string configuration = Directory.GetParent(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory))!.Name;
        string cli = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..",
            "RazorFmt.Cli", "bin", configuration, "net10.0", "RazorFmt.Cli.dll"));
        Assert.True(File.Exists(cli), $"CLI was not built: {cli}");

        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        start.ArgumentList.Add(cli);
        foreach (string arg in arguments) start.ArgumentList.Add(arg);
        return start;
    }
}
