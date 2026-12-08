namespace QuadDir.Models;

public enum SplitOrientation
{
    Horizontal, // Left | Right (columns)
    Vertical    // Top / Bottom (rows)
}

/// <summary>
/// Recursive binary split tree supporting unlimited N panes and arbitrary persisted split ratios.
/// </summary>
public sealed class LayoutNode
{
    public string? PaneId { get; set; }
    public SplitOrientation Orientation { get; set; } = SplitOrientation.Horizontal;
    public double Ratio { get; set; } = 0.5;
    public LayoutNode? First { get; set; }
    public LayoutNode? Second { get; set; }

    public bool IsLeaf => !string.IsNullOrEmpty(PaneId);

    public static LayoutNode Leaf(string paneId) => new() { PaneId = paneId };

    public static LayoutNode Split(SplitOrientation orientation, double ratio, LayoutNode first, LayoutNode second) => new()
    {
        Orientation = orientation,
        Ratio = Math.Clamp(ratio, 0.12, 0.88),
        First = first,
        Second = second
    };

    public List<string> GetLeafPaneIds()
    {
        var ids = new List<string>();
        CollectLeaves(this, ids);
        return ids;
    }

    private static void CollectLeaves(LayoutNode? node, List<string> ids)
    {
        if (node is null) return;
        if (node.IsLeaf && node.PaneId is not null)
        {
            ids.Add(node.PaneId);
            return;
        }
        CollectLeaves(node.First, ids);
        CollectLeaves(node.Second, ids);
    }

    public LayoutNode Clone()
    {
        if (IsLeaf) return Leaf(PaneId!);
        return Split(Orientation, Ratio, First!.Clone(), Second!.Clone());
    }

    public static LayoutNode SplitLeaf(LayoutNode root, string targetPaneId, string newPaneId, SplitOrientation orientation, double ratio = 0.5)
    {
        if (root.IsLeaf)
        {
            if (string.Equals(root.PaneId, targetPaneId, StringComparison.Ordinal))
            {
                return Split(orientation, ratio, Leaf(targetPaneId), Leaf(newPaneId));
            }
            return root;
        }

        if (root.First is not null)
            root.First = SplitLeaf(root.First, targetPaneId, newPaneId, orientation, ratio);
        if (root.Second is not null)
            root.Second = SplitLeaf(root.Second, targetPaneId, newPaneId, orientation, ratio);
        return root;
    }

    public static LayoutNode? RemoveLeaf(LayoutNode root, string targetPaneId)
    {
        if (root.IsLeaf)
        {
            return string.Equals(root.PaneId, targetPaneId, StringComparison.Ordinal) ? null : root;
        }

        if (root.First is not null && root.First.IsLeaf && string.Equals(root.First.PaneId, targetPaneId, StringComparison.Ordinal))
            return root.Second;

        if (root.Second is not null && root.Second.IsLeaf && string.Equals(root.Second.PaneId, targetPaneId, StringComparison.Ordinal))
            return root.First;

        var newFirst = root.First is null ? null : RemoveLeaf(root.First, targetPaneId);
        var newSecond = root.Second is null ? null : RemoveLeaf(root.Second, targetPaneId);

        if (newFirst is null) return newSecond;
        if (newSecond is null) return newFirst;

        root.First = newFirst;
        root.Second = newSecond;
        return root;
    }
}

public sealed record SnapLayoutPreset(
    string Key,
    string Name,
    string Category,
    int PaneCount,
    Func<IReadOnlyList<string>, LayoutNode> BuildTree);

public static class SnapLayoutPresets
{
    public static IReadOnlyList<SnapLayoutPreset> All { get; } =
    [
        // 1~2 Panes
        new("single", "단일 (1)", "1~2 패널", 1,
            p => LayoutNode.Leaf(p[0])),

        new("v2_50_50", "좌우 5:5 (2)", "1~2 패널", 2,
            p => LayoutNode.Split(SplitOrientation.Horizontal, 0.5, LayoutNode.Leaf(p[0]), LayoutNode.Leaf(p[1]))),

        new("v2_70_30", "좌 크게 7:3 (2)", "1~2 패널", 2,
            p => LayoutNode.Split(SplitOrientation.Horizontal, 0.7, LayoutNode.Leaf(p[0]), LayoutNode.Leaf(p[1]))),

        new("v2_30_70", "우 크게 3:7 (2)", "1~2 패널", 2,
            p => LayoutNode.Split(SplitOrientation.Horizontal, 0.3, LayoutNode.Leaf(p[0]), LayoutNode.Leaf(p[1]))),

        new("h2_50_50", "상하 5:5 (2)", "1~2 패널", 2,
            p => LayoutNode.Split(SplitOrientation.Vertical, 0.5, LayoutNode.Leaf(p[0]), LayoutNode.Leaf(p[1]))),

        new("h2_70_30", "상 크게 7:3 (2)", "1~2 패널", 2,
            p => LayoutNode.Split(SplitOrientation.Vertical, 0.7, LayoutNode.Leaf(p[0]), LayoutNode.Leaf(p[1]))),

        // 3 Panes
        new("l1_r2", "좌 메인 + 우 2단 (3)", "3 패널", 3,
            p => LayoutNode.Split(SplitOrientation.Horizontal, 0.6,
                LayoutNode.Leaf(p[0]),
                LayoutNode.Split(SplitOrientation.Vertical, 0.5, LayoutNode.Leaf(p[1]), LayoutNode.Leaf(p[2])))),

        new("t2_b1", "상 2개 + 하 와이드 (3)", "3 패널", 3,
            p => LayoutNode.Split(SplitOrientation.Vertical, 0.62,
                LayoutNode.Split(SplitOrientation.Horizontal, 0.5, LayoutNode.Leaf(p[0]), LayoutNode.Leaf(p[1])),
                LayoutNode.Leaf(p[2]))),

        new("v3_equal", "세로 3분할 (3)", "3 패널", 3,
            p => LayoutNode.Split(SplitOrientation.Horizontal, 0.333,
                LayoutNode.Leaf(p[0]),
                LayoutNode.Split(SplitOrientation.Horizontal, 0.5, LayoutNode.Leaf(p[1]), LayoutNode.Leaf(p[2])))),

        new("v3_center", "중앙 메인 25:50:25 (3)", "3 패널", 3,
            p => LayoutNode.Split(SplitOrientation.Horizontal, 0.25,
                LayoutNode.Leaf(p[0]),
                LayoutNode.Split(SplitOrientation.Horizontal, 0.667, LayoutNode.Leaf(p[1]), LayoutNode.Leaf(p[2])))),

        // 4~6 Panes
        new("quad_2x2", "클래식 2×2 (4)", "4~6 패널", 4,
            p => LayoutNode.Split(SplitOrientation.Vertical, 0.5,
                LayoutNode.Split(SplitOrientation.Horizontal, 0.5, LayoutNode.Leaf(p[0]), LayoutNode.Leaf(p[1])),
                LayoutNode.Split(SplitOrientation.Horizontal, 0.5, LayoutNode.Leaf(p[2]), LayoutNode.Leaf(p[3])))),

        new("l1_r3", "좌 메인 + 우 3단 (4)", "4~6 패널", 4,
            p => LayoutNode.Split(SplitOrientation.Horizontal, 0.58,
                LayoutNode.Leaf(p[0]),
                LayoutNode.Split(SplitOrientation.Vertical, 0.333,
                    LayoutNode.Leaf(p[1]),
                    LayoutNode.Split(SplitOrientation.Vertical, 0.5, LayoutNode.Leaf(p[2]), LayoutNode.Leaf(p[3]))))),

        new("t1_b3", "상 메인 + 하 3개 (4)", "4~6 패널", 4,
            p => LayoutNode.Split(SplitOrientation.Vertical, 0.58,
                LayoutNode.Leaf(p[0]),
                LayoutNode.Split(SplitOrientation.Horizontal, 0.333,
                    LayoutNode.Leaf(p[1]),
                    LayoutNode.Split(SplitOrientation.Horizontal, 0.5, LayoutNode.Leaf(p[2]), LayoutNode.Leaf(p[3]))))),

        new("l1_r4", "좌 메인 + 우 2×2 (5)", "4~6 패널", 5,
            p => LayoutNode.Split(SplitOrientation.Horizontal, 0.44,
                LayoutNode.Leaf(p[0]),
                LayoutNode.Split(SplitOrientation.Vertical, 0.5,
                    LayoutNode.Split(SplitOrientation.Horizontal, 0.5, LayoutNode.Leaf(p[1]), LayoutNode.Leaf(p[2])),
                    LayoutNode.Split(SplitOrientation.Horizontal, 0.5, LayoutNode.Leaf(p[3]), LayoutNode.Leaf(p[4]))))),

        new("grid_2x3", "2×3 그리드 (6)", "4~6 패널", 6,
            p => LayoutNode.Split(SplitOrientation.Vertical, 0.5,
                LayoutNode.Split(SplitOrientation.Horizontal, 0.333,
                    LayoutNode.Leaf(p[0]),
                    LayoutNode.Split(SplitOrientation.Horizontal, 0.5, LayoutNode.Leaf(p[1]), LayoutNode.Leaf(p[2]))),
                LayoutNode.Split(SplitOrientation.Horizontal, 0.333,
                    LayoutNode.Leaf(p[3]),
                    LayoutNode.Split(SplitOrientation.Horizontal, 0.5, LayoutNode.Leaf(p[4]), LayoutNode.Leaf(p[5])))))
    ];

    public static LayoutNode FromLegacyLayoutMode(LayoutMode mode, IReadOnlyList<string> paneIds)
    {
        var key = mode switch
        {
            LayoutMode.Single => "single",
            LayoutMode.Vertical1x2 => "v2_50_50",
            LayoutMode.Horizontal2x1 => "h2_50_50",
            LayoutMode.Vertical1x3 => "v3_equal",
            LayoutMode.Left1Right2 => "l1_r2",
            LayoutMode.Top2Bottom1 => "t2_b1",
            LayoutMode.Left1Right3 => "l1_r3",
            _ => "quad_2x2"
        };

        var preset = All.First(x => x.Key == key);
        return preset.BuildTree(paneIds);
    }
}
