using QuadDir.Models;
using Xunit;

namespace QuadDir.Tests;

public sealed class LayoutTreeTests
{
    [Theory]
    [InlineData(-0.5, 0.12)]
    [InlineData(0.05, 0.12)]
    [InlineData(0.5, 0.5)]
    [InlineData(0.95, 0.88)]
    [InlineData(2.0, 0.88)]
    public void Split_ClampsRatioWithinSafeBounds(double inputRatio, double expectedRatio)
    {
        var node = LayoutNode.Split(
            SplitOrientation.Horizontal,
            inputRatio,
            LayoutNode.Leaf("pane-1"),
            LayoutNode.Leaf("pane-2"));

        Assert.Equal(expectedRatio, node.Ratio);
        Assert.False(node.IsLeaf);
    }

    [Fact]
    public void SplitLeaf_SupportsArbitraryNestedSplits()
    {
        var root = LayoutNode.Leaf("pane-1");
        root = LayoutNode.SplitLeaf(root, "pane-1", "pane-2", SplitOrientation.Horizontal, 0.6);
        root = LayoutNode.SplitLeaf(root, "pane-2", "pane-3", SplitOrientation.Vertical, 0.4);
        root = LayoutNode.SplitLeaf(root, "pane-3", "pane-4", SplitOrientation.Horizontal, 0.5);
        root = LayoutNode.SplitLeaf(root, "pane-4", "pane-5", SplitOrientation.Vertical, 0.5);

        Assert.Equal(["pane-1", "pane-2", "pane-3", "pane-4", "pane-5"], root.GetLeafPaneIds());
    }

    [Fact]
    public void RemoveLeaf_CollapsesParentToRemainingSibling()
    {
        var root = LayoutNode.Split(
            SplitOrientation.Horizontal,
            0.5,
            LayoutNode.Leaf("pane-1"),
            LayoutNode.Split(
                SplitOrientation.Vertical,
                0.5,
                LayoutNode.Leaf("pane-2"),
                LayoutNode.Leaf("pane-3")));

        var afterRemove = LayoutNode.RemoveLeaf(root, "pane-2");

        Assert.NotNull(afterRemove);
        Assert.Equal(["pane-1", "pane-3"], afterRemove!.GetLeafPaneIds());
        Assert.True(afterRemove.Second!.IsLeaf);
        Assert.Equal("pane-3", afterRemove.Second.PaneId);
    }

    [Fact]
    public void RemoveLeaf_LastRemainingLeafReturnsNull()
    {
        var root = LayoutNode.Leaf("pane-1");
        Assert.Null(LayoutNode.RemoveLeaf(root, "pane-1"));
    }

    [Fact]
    public void Clone_CreatesIndependentDeepCopy()
    {
        var original = LayoutNode.Split(
            SplitOrientation.Horizontal,
            0.7,
            LayoutNode.Leaf("pane-1"),
            LayoutNode.Leaf("pane-2"));

        var clone = original.Clone();
        clone.Ratio = 0.3;
        clone.First!.PaneId = "pane-99";

        Assert.Equal(0.7, original.Ratio);
        Assert.Equal("pane-1", original.First!.PaneId);
    }

    [Fact]
    public void AllSnapPresets_BuildValidTreesMatchingDeclaredPaneCount()
    {
        var paneIds = Enumerable.Range(1, 8).Select(i => $"pane-{i}").ToList();

        Assert.NotEmpty(SnapLayoutPresets.All);
        Assert.Equal(SnapLayoutPresets.All.Count, SnapLayoutPresets.All.Select(p => p.Key).Distinct().Count());

        foreach (var preset in SnapLayoutPresets.All)
        {
            var tree = preset.BuildTree(paneIds);
            var leaves = tree.GetLeafPaneIds();

            Assert.Equal(preset.PaneCount, leaves.Count);
            Assert.Equal(paneIds.Take(preset.PaneCount).ToList(), leaves);
        }
    }

    [Theory]
    [InlineData(LayoutMode.Single, 1)]
    [InlineData(LayoutMode.Vertical1x2, 2)]
    [InlineData(LayoutMode.Horizontal2x1, 2)]
    [InlineData(LayoutMode.Vertical1x3, 3)]
    [InlineData(LayoutMode.Left1Right2, 3)]
    [InlineData(LayoutMode.Top2Bottom1, 3)]
    [InlineData(LayoutMode.Left1Right3, 4)]
    [InlineData(LayoutMode.Quad2x2, 4)]
    public void FromLegacyLayoutMode_MigratesEveryMode(LayoutMode mode, int expectedPanes)
    {
        var ids = new[] { "pane-1", "pane-2", "pane-3", "pane-4" };
        var tree = SnapLayoutPresets.FromLegacyLayoutMode(mode, ids);

        Assert.Equal(expectedPanes, tree.GetLeafPaneIds().Count);
    }
}
