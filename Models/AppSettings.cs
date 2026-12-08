namespace QuadDir.Models;

public enum TriStateOverride
{
    Inherit,
    AlwaysOn,
    AlwaysOff
}

public sealed record ThemeInfo(
    string Key,
    string DisplayName,
    string ResourcePath,
    bool IsDark,
    string PrimaryPreviewHex,
    string AccentPreviewHex);

public static class ThemeCatalog
{
    public static IReadOnlyList<ThemeInfo> All { get; } =
    [
        new("Light", "라이트 (기본)", "Themes/LightTheme.xaml", false, "#FFFFFF", "#2563EB"),
        new("Dark", "다크 (미드나잇)", "Themes/DarkTheme.xaml", true, "#151C2B", "#60A5FA"),
        new("IronManDark", "아이언맨 다크 (Mark 85)", "Themes/IronManDarkTheme.xaml", true, "#3D1119", "#F59E0B"),
        new("CyberpunkDark", "사이버펑크 다크 (네온)", "Themes/CyberpunkDarkTheme.xaml", true, "#151930", "#EC4899"),
        new("MatrixDark", "매트릭스 다크 (터미널)", "Themes/MatrixDarkTheme.xaml", true, "#08100B", "#22C55E"),
        new("NordDark", "노드 다크 (아틱)", "Themes/NordDarkTheme.xaml", true, "#2E3440", "#88C0D0")
    ];

    public static ThemeInfo Resolve(string? key, bool fallbackDark = false)
    {
        if (!string.IsNullOrWhiteSpace(key))
        {
            var found = All.FirstOrDefault(t => string.Equals(t.Key, key, StringComparison.OrdinalIgnoreCase));
            if (found is not null) return found;
        }
        return fallbackDark ? All[1] : All[0];
    }
}

public sealed class AppSettings
{
    public LayoutMode Layout { get; set; } = LayoutMode.Quad2x2;
    public LayoutNode? LayoutTree { get; set; }
    public string ThemeName { get; set; } = string.Empty;
    public bool IsDarkTheme { get; set; } = false;
    public bool ShowHiddenFiles { get; set; } = false;
    public bool EnableColorCoding { get; set; } = true;
    public bool ShowFolderTree { get; set; } = false;
    public bool ShowPreviewPane { get; set; } = false;
    public bool ShowDriveBar { get; set; } = true;

    public double WindowWidth { get; set; } = 1440;
    public double WindowHeight { get; set; } = 880;
    public bool WindowMaximized { get; set; } = false;

    public List<PaneSavedState> Panes { get; set; } = [];
    public List<FavoriteItem> Favorites { get; set; } = [];
    public List<WorkspacePreset> Workspaces { get; set; } = [];
    public List<ColorRule> ColorRules { get; set; } = [];
}

public sealed class PaneSavedState
{
    public string Id { get; set; } = string.Empty;
    public List<string> Tabs { get; set; } = [];
    public int ActiveTabIndex { get; set; }
    public PaneCustomization Customization { get; set; } = new();
}

public sealed class PaneCustomization
{
    public string Label { get; set; } = string.Empty;
    public string HomePath { get; set; } = string.Empty;

    // Empty string = follow active Light/Dark theme default
    public string BackgroundHex { get; set; } = string.Empty;
    public string HeaderHex { get; set; } = string.Empty;
    public string AccentHex { get; set; } = string.Empty;
    public string TextHex { get; set; } = string.Empty;

    public bool AlternatingRows { get; set; } = false;
    public double FontSize { get; set; } = 12.0;
    public PaneViewMode DefaultViewMode { get; set; } = PaneViewMode.Details;

    public bool ShowSizeColumn { get; set; } = true;
    public bool ShowTypeColumn { get; set; } = true;
    public bool ShowDateColumn { get; set; } = true;

    public TriStateOverride DriveBarOverride { get; set; } = TriStateOverride.Inherit;
    public TriStateOverride HiddenFilesOverride { get; set; } = TriStateOverride.Inherit;
    public TriStateOverride ColorCodingOverride { get; set; } = TriStateOverride.Inherit;

    public PaneCustomization Clone() => new()
    {
        Label = Label,
        HomePath = HomePath,
        BackgroundHex = BackgroundHex,
        HeaderHex = HeaderHex,
        AccentHex = AccentHex,
        TextHex = TextHex,
        AlternatingRows = AlternatingRows,
        FontSize = FontSize,
        DefaultViewMode = DefaultViewMode,
        ShowSizeColumn = ShowSizeColumn,
        ShowTypeColumn = ShowTypeColumn,
        ShowDateColumn = ShowDateColumn,
        DriveBarOverride = DriveBarOverride,
        HiddenFilesOverride = HiddenFilesOverride,
        ColorCodingOverride = ColorCodingOverride
    };

    public void CopyVisualsFrom(PaneCustomization source)
    {
        BackgroundHex = source.BackgroundHex;
        HeaderHex = source.HeaderHex;
        AccentHex = source.AccentHex;
        TextHex = source.TextHex;
        AlternatingRows = source.AlternatingRows;
        FontSize = source.FontSize;
        DefaultViewMode = source.DefaultViewMode;
        ShowSizeColumn = source.ShowSizeColumn;
        ShowTypeColumn = source.ShowTypeColumn;
        ShowDateColumn = source.ShowDateColumn;
        DriveBarOverride = source.DriveBarOverride;
        HiddenFilesOverride = source.HiddenFilesOverride;
        ColorCodingOverride = source.ColorCodingOverride;
    }
}

public sealed class FavoriteItem
{
    public string Name { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
}

public sealed class WorkspacePreset
{
    public string Name { get; set; } = string.Empty;
    public LayoutMode Layout { get; set; } = LayoutMode.Quad2x2;
    public LayoutNode? LayoutTree { get; set; }
    public List<PaneSavedState> Panes { get; set; } = [];
}

public sealed class ColorRule
{
    public string Label { get; set; } = string.Empty;
    public string Extensions { get; set; } = string.Empty; // comma-separated, e.g. ".zip,.7z,.rar"
    public string LightColorHex { get; set; } = "#2563EB";
    public string DarkColorHex { get; set; } = "#60A5FA";
}
