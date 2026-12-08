using System.Collections.ObjectModel;
using System.Windows;
using QuadDir.Models;
using QuadDir.Services;

namespace QuadDir.Dialogs;

public partial class SettingsDialog : Window
{
    private readonly ObservableCollection<ColorRule> _rules;

    public SettingsDialog()
    {
        InitializeComponent();

        var s = App.SettingsService.Current;
        var currentTheme = ThemeCatalog.Resolve(s.ThemeName, s.IsDarkTheme);
        foreach (var theme in ThemeCatalog.All)
        {
            var item = new System.Windows.Controls.ComboBoxItem
            {
                Content = theme.DisplayName,
                Tag = theme.Key
            };
            ThemeCombo.Items.Add(item);
            if (string.Equals(theme.Key, currentTheme.Key, StringComparison.OrdinalIgnoreCase))
            {
                ThemeCombo.SelectedItem = item;
            }
        }
        ShowHiddenCheck.IsChecked = s.ShowHiddenFiles;
        ShowDriveBarCheck.IsChecked = s.ShowDriveBar;
        ColorCodingCheck.IsChecked = s.EnableColorCoding;
        PortableModeCheck.IsChecked = App.SettingsService.IsPortableMode;
        SettingsPathText.Text = $"현재 설정 경로: {App.SettingsService.ActiveSettingsPath}";

        _rules = new ObservableCollection<ColorRule>(
            s.ColorRules.Select(r => new ColorRule
            {
                Label = r.Label,
                Extensions = r.Extensions,
                LightColorHex = r.LightColorHex,
                DarkColorHex = r.DarkColorHex
            }));
        ColorRulesGrid.ItemsSource = _rules;
    }

    private void AddRule_Click(object sender, RoutedEventArgs e)
    {
        _rules.Add(new ColorRule
        {
            Label = "새 규칙",
            Extensions = ".ext",
            LightColorHex = "#2563EB",
            DarkColorHex = "#60A5FA"
        });
    }

    private void DeleteRule_Click(object sender, RoutedEventArgs e)
    {
        if (ColorRulesGrid.SelectedItem is ColorRule rule)
        {
            _rules.Remove(rule);
        }
    }

    private void ResetRules_Click(object sender, RoutedEventArgs e)
    {
        _rules.Clear();
        foreach (var r in ColorCodingService.CreateDefaultRules())
            _rules.Add(r);
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        var s = App.SettingsService.Current;
        var selectedThemeKey = (ThemeCombo.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Tag as string ?? "Light";
        var resolvedTheme = ThemeCatalog.Resolve(selectedThemeKey);
        s.ThemeName = resolvedTheme.Key;
        s.IsDarkTheme = resolvedTheme.IsDark;
        s.ShowHiddenFiles = ShowHiddenCheck.IsChecked == true;
        s.ShowDriveBar = ShowDriveBarCheck.IsChecked == true;
        s.EnableColorCoding = ColorCodingCheck.IsChecked == true;
        s.ColorRules = _rules.ToList();

        bool wantPortable = PortableModeCheck.IsChecked == true;
        if (wantPortable != App.SettingsService.IsPortableMode)
        {
            if (!App.SettingsService.TogglePortableMode(wantPortable, out var error))
            {
                MessageBox.Show($"포터블 모드 변경 실패:\n{error}", "QuadDir", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        else
        {
            App.SettingsService.Save();
        }

        App.ApplyTheme(s.ThemeName);
        DialogResult = true;
    }
}
