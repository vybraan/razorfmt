using System.Diagnostics;
using RazorFmt.Core;

namespace RazorFmt.Core.Tests;

public class CompilationTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void FormattedRazorStillCompiles(bool splitTags, bool wrapAttributes)
    {
        string root = Path.Combine(Path.GetTempPath(), "razorfmt-compile-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            File.WriteAllText(Path.Combine(root, "CompileFixture.csproj"), """
                <Project Sdk="Microsoft.NET.Sdk.Razor">
                  <PropertyGroup>
                    <TargetFramework>net10.0</TargetFramework>
                    <Nullable>enable</Nullable>
                    <ImplicitUsings>enable</ImplicitUsings>
                  </PropertyGroup>
                  <ItemGroup>
                    <FrameworkReference Include="Microsoft.AspNetCore.App" />
                  </ItemGroup>
                </Project>
                """);

            const string source = """
                @using System.Collections.Generic
                @using Microsoft.AspNetCore.Components

                <div class="card"><h1>@Title</h1>
                    @if (Items.Count > 0)
                    {
                        <ul>
                            @foreach (var item in Items)
                            {
                                <li>@item</li>
                            }
                        </ul>
                    }
                    else
                    {
                        <p>Empty</p>
                    }
                    <input class="primary large" type="text" title="Add an item" placeholder="Item name" />
                    <button class="primary" @onclick="Add">Add</button>
                </div>

                @code {
                    private string Title { get; } = "Items";
                    private List<string> Items { get; } = new() { "a", "b" };

                    private void Add() => Items.Add("x");

                    private RenderFragment Badge() => @<span class="badge">@Title</span>;
                }
                """;

            var result = new RazorFormatter().Format(source, new FormatterOptions
            {
                SplitTags = splitTags,
                WrapAttributes = wrapAttributes,
                MaxLineLength = 40,
            });

            Assert.True(result.Success, string.Join(", ", result.Diagnostics));
            File.WriteAllText(Path.Combine(root, "Component.razor"), result.FormattedText);

            var (exitCode, output) = Build(root);
            Assert.True(exitCode == 0, output);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static (int ExitCode, string Output) Build(string directory)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            WorkingDirectory = directory,
        };
        start.ArgumentList.Add("build");
        start.ArgumentList.Add("CompileFixture.csproj");
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add("Release");
        start.ArgumentList.Add("--nologo");

        using var process = Process.Start(start)!;
        string stdout = process.StandardOutput.ReadToEnd();
        string stderr = process.StandardError.ReadToEnd();
        Assert.True(process.WaitForExit(120_000), "Razor compile timed out");
        return (process.ExitCode, stdout + stderr);
    }
}
