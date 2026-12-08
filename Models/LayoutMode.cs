namespace QuadDir.Models;

public enum LayoutMode
{
    Quad2x2,       // 4 panes: 2x2 classic Q-Dir grid
    Vertical1x2,   // 2 panes: Left | Right
    Horizontal2x1, // 2 panes: Top / Bottom
    Vertical1x3,   // 3 panes: 3 vertical columns
    Horizontal3x1, // 3 panes: 3 horizontal rows
    Left1Right2,   // 3 panes: 1 tall left + 2 stacked right
    Top2Bottom1,   // 3 panes: 2 top + 1 wide bottom
    Left1Right3,   // 4 panes: 1 tall left + 3 stacked right
    Single         // 1 pane maximized
}

public enum PaneViewMode
{
    Details,
    Tiles
}

public enum SortField
{
    Name,
    Size,
    Type,
    DateModified
}
