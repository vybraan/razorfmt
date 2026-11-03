using RazorFmt.Cli;

namespace RazorFmt.Core.Tests;

public class UnifiedDiffTests
{
    [Fact]
    public void ReturnsEmptyWhenTextsMatch()
    {
        Assert.Equal("", UnifiedDiff.Create("a\nb\n", "a\nb\n", "old.razor", "new.razor"));
    }

    [Fact]
    public void EmitsContextAndChangedLines()
    {
        string diff = UnifiedDiff.Create(
            "one\ntwo\nthree\n",
            "one\nTWO\nthree\n",
            "a.razor",
            "b.razor");

        Assert.Equal(
            "--- a.razor\n" +
            "+++ b.razor\n" +
            "@@ -1,3 +1,3 @@\n" +
            " one\n" +
            "-two\n" +
            "+TWO\n" +
            " three\n",
            diff);
    }

    [Fact]
    public void HandlesInsertionsAndDeletions()
    {
        string diff = UnifiedDiff.Create(
            "a\nb\n",
            "a\nx\nb\ny\n",
            "file.razor",
            "file.razor");

        Assert.Contains("+x", diff);
        Assert.Contains("+y", diff);
        Assert.DoesNotContain("-a", diff);
        Assert.DoesNotContain("-b", diff);
    }

    [Fact]
    public void NormalizesCrLfForDiffing()
    {
        string diff = UnifiedDiff.Create(
            "one\r\ntwo\r\n",
            "one\r\nTWO\r\n",
            "file.razor",
            "file.razor");

        Assert.Contains("-two", diff);
        Assert.Contains("+TWO", diff);
    }

    [Fact]
    public void SeparatesDistantChangesIntoHunks()
    {
        string diff = UnifiedDiff.Create(
            "1\n2\n3\n4\n5\n6\n7\n8\n9\n10\n11\n12\n13\n14\n15\n16\n17\n18\n19\n20\n",
            "1\nX\n3\n4\n5\n6\n7\n8\n9\n10\n11\n12\n13\n14\nY\n16\n17\n18\n19\n20\n",
            "file.razor",
            "file.razor");

        Assert.Equal(2, diff.Split("@@ -", StringSplitOptions.None).Length - 1);
        Assert.Contains("+X", diff);
        Assert.Contains("+Y", diff);
    }
}
