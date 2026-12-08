using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using QuadDir.Models;

namespace QuadDir.Dialogs;

public partial class PaneCustomizeDialog : Window
{
    private readonly int _paneIndex;
    private readonly string _currentPath;
    private bool _suppressPreview;

    public PaneCustomization Result { get; private set; }
    public bool ApplyVisualsToAllPanes { get; private set; }

    private sealed record ColorPreset(string Name, string BgLight, string HeaderLight, string Accent, string BgDark, string HeaderDark);

    private static readonly ColorPreset[] Presets =
    [
        new("기본 테마", "", "", "", "", ""),
        new("스카이 블루", "#F4F9FF", "#DBEAFE", "#2563EB", "#131F33", "#1A2E4C"),
        new("민트 그린", "#F2FBF7", "#D1FAE5", "#059669", "#11241E", "#16352B"),
        new("웜 앰버", "#FFFBF2", "#FEF3C7", "#D97706", "#261E12", "#382A16"),
        new("소프트 로즈", "#FFF5F7", "#FFE4E6", "#E11D48", "#29161C", "#3D1D27"),
        new("라벤더", "#F9F5FF", "#EDE9FE", "#7C3AED", "#1E1730", "#2C2047"),
        new("시안 틸", "#F0FDFA", "#CCFBF1", "#0D9488", "#102526", "#163638"),
        new("슬레이트", "#F8FAFC", "#E2E8F0", "#475569", "#1B2230", "#263042")
    ];

    public PaneCustomizeDialog(int paneIndex, string currentPath, PaneCustomization current)
    {
        InitializeComponent();
        _paneIndex = paneIndex;
        _currentPath = currentPath;
        Result = current.Clone();

        Title = $"패널 {paneIndex + 1} 커스터마이징";
        BuildPresetButtons();
        LoadFromModel(Result);
        Loaded += (_, _) => UpdateLivePreview();
    }

    private void BuildPresetButtons()
    {
        PresetSwatchesPanel.Children.Clear();
        bool isDark = App.SettingsService.Current.IsDarkTheme;

        foreach (var preset in Presets)
        {
            var bgHex = isDark ? preset.BgDark : preset.BgLight;
            var headerHex = isDark ? preset.HeaderDark : preset.HeaderLight;

            var btn = new Button
            {
                Style = (Style)FindResource("SecondaryButtonStyle"),
                Padding = new Thickness(7, 4, 8, 4),
                Margin = new Thickness(0, 0, 6, 6)
            };

            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var dot = new Border
            {
                Width = 14,
                Height = 14,
                CornerRadius = new CornerRadius(7),
                Margin = new Thickness(0, 0, 6, 0),
                BorderBrush = (Brush)FindResource("InputBorderBrush"),
                BorderThickness = new Thickness(1),
                Background = TryParseBrush(preset.Accent) ?? (Brush)FindResource("PaneHeaderBgBrush")
            };
            row.Children.Add(dot);
            row.Children.Add(new TextBlock { Text = preset.Name, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center });

            btn.Content = row;
            btn.Click += (_, _) =>
            {
                _suppressPreview = true;
                BgHexBox.Text = bgHex;
                HeaderHexBox.Text = headerHex;
                AccentHexBox.Text = preset.Accent;
                TextHexBox.Text = string.Empty;
                _suppressPreview = false;
                UpdateLivePreview();
            };

            PresetSwatchesPanel.Children.Add(btn);
        }
    }

    private void LoadFromModel(PaneCustomization c)
    {
        _suppressPreview = true;

        BgHexBox.Text = c.BackgroundHex;
        HeaderHexBox.Text = c.HeaderHex;
        AccentHexBox.Text = c.AccentHex;
        TextHexBox.Text = c.TextHex;

        LabelBox.Text = c.Label;
        HomePathBox.Text = c.HomePath;

        FontSizeSlider.Value = Math.Clamp(c.FontSize, 10, 18);
        FontSizeLabel.Text = $"{FontSizeSlider.Value:0} pt";
        AlternatingRowsCheck.IsChecked = c.AlternatingRows;

        SelectComboByTag(ViewModeCombo, c.DefaultViewMode.ToString());
        ShowSizeColCheck.IsChecked = c.ShowSizeColumn;
        ShowTypeColCheck.IsChecked = c.ShowTypeColumn;
        ShowDateColCheck.IsChecked = c.ShowDateColumn;

        SelectComboByTag(DriveBarCombo, c.DriveBarOverride.ToString());
        SelectComboByTag(HiddenFilesCombo, c.HiddenFilesOverride.ToString());
        SelectComboByTag(ColorCodingCombo, c.ColorCodingOverride.ToString());

        _suppressPreview = false;
        UpdateLivePreview();
    }

    private void SaveToModel()
    {
        Result.BackgroundHex = BgHexBox.Text.Trim();
        Result.HeaderHex = HeaderHexBox.Text.Trim();
        Result.AccentHex = AccentHexBox.Text.Trim();
        Result.TextHex = TextHexBox.Text.Trim();

        Result.Label = LabelBox.Text.Trim();
        Result.HomePath = HomePathBox.Text.Trim();

        Result.FontSize = Math.Round(FontSizeSlider.Value);
        Result.AlternatingRows = AlternatingRowsCheck.IsChecked == true;
        Result.DefaultViewMode = ParseComboEnum(ViewModeCombo, PaneViewMode.Details);

        Result.ShowSizeColumn = ShowSizeColCheck.IsChecked == true;
        Result.ShowTypeColumn = ShowTypeColCheck.IsChecked == true;
        Result.ShowDateColumn = ShowDateColCheck.IsChecked == true;

        Result.DriveBarOverride = ParseComboEnum(DriveBarCombo, TriStateOverride.Inherit);
        Result.HiddenFilesOverride = ParseComboEnum(HiddenFilesCombo, TriStateOverride.Inherit);
        Result.ColorCodingOverride = ParseComboEnum(ColorCodingCombo, TriStateOverride.Inherit);
    }

    private void UpdateLivePreview()
    {
        if (_suppressPreview || !IsLoaded) return;

        var bgBrush = TryParseBrush(BgHexBox.Text) ?? (Brush)FindResource("PaneBgBrush");
        var headerBrush = TryParseBrush(HeaderHexBox.Text) ?? (Brush)FindResource("PaneActiveHeaderBgBrush");
        var accentBrush = TryParseBrush(AccentHexBox.Text) ?? (Brush)FindResource("AccentBrush");
        var textBrush = TryParseBrush(TextHexBox.Text) ?? (Brush)FindResource("TextPrimaryBrush");

        BgSwatch.Background = bgBrush;
        HeaderSwatch.Background = headerBrush;
        AccentSwatch.Background = accentBrush;
        TextSwatch.Background = textBrush;

        PreviewOuterBorder.BorderBrush = accentBrush;
        PreviewOuterBorder.Background = bgBrush;
        PreviewHeaderBorder.Background = headerBrush;
        PreviewBadge.Background = accentBrush;

        var label = LabelBox.Text.Trim();
        PreviewBadgeText.Text = string.IsNullOrEmpty(label) ? $"{_paneIndex + 1}" : $"{_paneIndex + 1} · {label}";
        PreviewTabText.Foreground = textBrush;

        double fs = Math.Round(FontSizeSlider.Value);
        PreviewRow1.FontSize = fs;
        PreviewRow2.FontSize = fs;
        PreviewRow3.FontSize = fs;
        PreviewRow1.Foreground = textBrush;
        PreviewRow2.Foreground = textBrush;
        PreviewRow3.Foreground = textBrush;

        PreviewAltRow.Background = AlternatingRowsCheck.IsChecked == true
            ? CreateSubtleStripeBrush(bgBrush)
            : Brushes.Transparent;
    }

    public static Brush CreateSubtleStripeBrush(Brush baseBg)
    {
        if (baseBg is SolidColorBrush scb)
        {
            var c = scb.Color;
            double lum = 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
            int delta = lum > 128 ? -10 : 12;
            var striped = Color.FromRgb(
                (byte)Math.Clamp(c.R + delta, 0, 255),
                (byte)Math.Clamp(c.G + delta, 0, 255),
                (byte)Math.Clamp(c.B + delta, 0, 255));
            var brush = new SolidColorBrush(striped);
            brush.Freeze();
            return brush;
        }
        return Brushes.Transparent;
    }

    public static Brush? TryParseBrush(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return null;
        try
        {
            var normalized = hex.Trim();
            if (!normalized.StartsWith('#')) normalized = "#" + normalized;
            if (normalized.Length is not (4 or 7 or 9)) return null;
            var color = (Color)ColorConverter.ConvertFromString(normalized);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
        catch
        {
            return null;
        }
    }

    private static void SelectComboByTag(ComboBox combo, string tag)
    {
        foreach (ComboBoxItem item in combo.Items)
        {
            if (string.Equals(item.Tag?.ToString(), tag, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedItem = item;
                return;
            }
        }
        if (combo.Items.Count > 0) combo.SelectedIndex = 0;
    }

    private static TEnum ParseComboEnum<TEnum>(ComboBox combo, TEnum fallback) where TEnum : struct
    {
        if (combo.SelectedItem is ComboBoxItem item &&
            item.Tag is string tag &&
            Enum.TryParse<TEnum>(tag, out var parsed))
        {
            return parsed;
        }
        return fallback;
    }

    private void ColorHex_TextChanged(object sender, TextChangedEventArgs e) => UpdateLivePreview();
    private void PreviewField_Changed(object sender, TextChangedEventArgs e) => UpdateLivePreview();
    private void PreviewToggle_Changed(object sender, RoutedEventArgs e) => UpdateLivePreview();

    private void FontSizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (FontSizeLabel is not null)
            FontSizeLabel.Text = $"{Math.Round(FontSizeSlider.Value):0} pt";
        UpdateLivePreview();
    }

    private void ClearBg_Click(object sender, RoutedEventArgs e) => BgHexBox.Text = string.Empty;
    private void ClearHeader_Click(object sender, RoutedEventArgs e) => HeaderHexBox.Text = string.Empty;
    private void ClearAccent_Click(object sender, RoutedEventArgs e) => AccentHexBox.Text = string.Empty;
    private void ClearText_Click(object sender, RoutedEventArgs e) => TextHexBox.Text = string.Empty;

    private void UseCurrentPath_Click(object sender, RoutedEventArgs e) => HomePathBox.Text = _currentPath;

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        LoadFromModel(new PaneCustomization());
    }

    private void ApplyToAll_Click(object sender, RoutedEventArgs e)
    {
        SaveToModel();
        ApplyVisualsToAllPanes = true;
        DialogResult = true;
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        SaveToModel();
        ApplyVisualsToAllPanes = false;
        DialogResult = true;
    }
}
