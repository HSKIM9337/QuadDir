using QuadDir.Models;
using QuadDir.Native;
using Xunit;

namespace QuadDir.Tests;

public sealed class PaneTabStateAndInteropTests
{
    [Theory]
    [InlineData("", "내 PC")]
    [InlineData(@"C:\", @"C:\")]
    [InlineData(@"C:\Projects\QuadDir", "QuadDir")]
    [InlineData(@"D:\Logs\2026\", "2026")]
    public void PaneTabState_ComputesReadableTitle(string path, string expectedTitle)
    {
        var tab = new PaneTabState { CurrentPath = path };
        Assert.Equal(expectedTitle, tab.Title);
    }

    [Fact]
    public void PaneTabState_NotifiesCurrentPathAndTitleOnChange()
    {
        var tab = new PaneTabState();
        var changed = new List<string?>();
        tab.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        tab.CurrentPath = @"C:\Temp";

        Assert.Contains(nameof(PaneTabState.CurrentPath), changed);
        Assert.Contains(nameof(PaneTabState.Title), changed);
    }

    [Fact]
    public void ShellInterop_StrCmpLogicalW_SortsNaturallyByNumber()
    {
        var input = new[] { "log10.txt", "log2.txt", "log1.txt", "log20.txt" };
        Array.Sort(input, ShellInterop.StrCmpLogicalW);

        Assert.Equal(["log1.txt", "log2.txt", "log10.txt", "log20.txt"], input);
    }
}
