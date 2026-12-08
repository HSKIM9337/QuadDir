using System.IO;
using System.Text.Json;
using QuadDir.Models;

namespace QuadDir.Services;

/// <summary>
/// Persists settings locally as JSON. Supports Portable Mode (quaddir.settings.json next to QuadDir.exe)
/// or User Profile Mode (%APPDATA%\QuadDir\settings.json). Zero telemetry, zero network access.
/// </summary>
public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public AppSettings Current { get; private set; } = new();
    public bool IsPortableMode { get; private set; }
    public string ActiveSettingsPath { get; private set; } = string.Empty;

    private static string PortablePath => Path.Combine(AppContext.BaseDirectory, "quaddir.settings.json");

    private static string AppDataPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "QuadDir",
        "settings.json");

    public void Load()
    {
        if (File.Exists(PortablePath))
        {
            IsPortableMode = true;
            ActiveSettingsPath = PortablePath;
        }
        else
        {
            IsPortableMode = false;
            ActiveSettingsPath = AppDataPath;
        }

        if (File.Exists(ActiveSettingsPath))
        {
            try
            {
                var json = File.ReadAllText(ActiveSettingsPath);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (loaded is not null)
                {
                    Current = loaded;
                }
            }
            catch
            {
                Current = new AppSettings();
            }
        }

        EnsureDefaults();
    }

    public void Save()
    {
        try
        {
            var dir = Path.GetDirectoryName(ActiveSettingsPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            var json = JsonSerializer.Serialize(Current, JsonOptions);
            File.WriteAllText(ActiveSettingsPath, json);
        }
        catch
        {
            // Ignore write errors in read-only locations
        }
    }

    public bool TogglePortableMode(bool enablePortable, out string? error)
    {
        error = null;
        try
        {
            if (enablePortable)
            {
                ActiveSettingsPath = PortablePath;
                IsPortableMode = true;
                Save();
            }
            else
            {
                if (File.Exists(PortablePath))
                    File.Delete(PortablePath);
                ActiveSettingsPath = AppDataPath;
                IsPortableMode = false;
                Save();
            }
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private void EnsureDefaults()
    {
        if (Current.ColorRules.Count == 0)
        {
            Current.ColorRules = ColorCodingService.CreateDefaultRules();
        }

        if (Current.Favorites.Count == 0)
        {
            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            var downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

            if (Directory.Exists(desktop)) Current.Favorites.Add(new FavoriteItem { Name = "바탕 화면", Path = desktop });
            if (Directory.Exists(downloads)) Current.Favorites.Add(new FavoriteItem { Name = "다운로드", Path = downloads });
            if (Directory.Exists(docs)) Current.Favorites.Add(new FavoriteItem { Name = "문서", Path = docs });
            Current.Favorites.Add(new FavoriteItem { Name = "C: 드라이브", Path = @"C:\" });
        }

        if (Current.Panes.Count == 0)
        {
            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            var downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

            string[] defaults =
            [
                Directory.Exists(desktop) ? desktop : @"C:\",
                Directory.Exists(downloads) ? downloads : @"C:\",
                Directory.Exists(docs) ? docs : @"C:\",
                Directory.Exists(userProfile) ? userProfile : @"C:\"
            ];

            for (int i = 0; i < defaults.Length; i++)
            {
                Current.Panes.Add(new PaneSavedState
                {
                    Id = $"pane-{i + 1}",
                    Tabs = [defaults[i]],
                    ActiveTabIndex = 0
                });
            }
        }

        // Ensure every pane has a stable ID
        for (int i = 0; i < Current.Panes.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(Current.Panes[i].Id))
            {
                Current.Panes[i].Id = $"pane-{i + 1}";
            }
        }

        // Ensure LayoutTree exists (migrating legacy LayoutMode smoothly)
        if (Current.LayoutTree is null || Current.LayoutTree.GetLeafPaneIds().Count == 0)
        {
            var ids = Current.Panes.Select(p => p.Id).ToList();
            while (ids.Count < 4)
            {
                var id = $"pane-{ids.Count + 1}";
                Current.Panes.Add(new PaneSavedState
                {
                    Id = id,
                    Tabs = [Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)],
                    ActiveTabIndex = 0
                });
                ids.Add(id);
            }
            Current.LayoutTree = SnapLayoutPresets.FromLegacyLayoutMode(Current.Layout, ids);
        }
    }
}
