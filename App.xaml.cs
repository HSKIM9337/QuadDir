using System.IO;
using System.Windows;
using System.Windows.Threading;
using QuadDir.Services;

namespace QuadDir;

public partial class App : Application
{
    public static SettingsService SettingsService { get; private set; } = null!;
    private bool _smokeTestMode;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _smokeTestMode = e.Args.Any(a => string.Equals(a, "--smoke-test", StringComparison.OrdinalIgnoreCase));
        DispatcherUnhandledException += OnDispatcherUnhandledException;

        try
        {
            SettingsService = new SettingsService();
            SettingsService.Load();

            var resolvedTheme = Models.ThemeCatalog.Resolve(SettingsService.Current.ThemeName, SettingsService.Current.IsDarkTheme);
            SettingsService.Current.ThemeName = resolvedTheme.Key;
            SettingsService.Current.IsDarkTheme = resolvedTheme.IsDark;
            ApplyTheme(resolvedTheme.Key);

            var mainWindow = new MainWindow();
            MainWindow = mainWindow;

            if (_smokeTestMode)
            {
                mainWindow.ContentRendered += (_, _) =>
                {
                    WriteDiagnosticLog($"SMOKE_TEST_OK Title='{mainWindow.Title}'");
                    Shutdown(0);
                };
            }

            mainWindow.Show();
        }
        catch (Exception ex)
        {
            WriteDiagnosticLog($"STARTUP_ERROR: {ex}");
            if (_smokeTestMode)
            {
                Shutdown(1);
                return;
            }
            MessageBox.Show(
                $"시작 중 오류가 발생했습니다:\n{ex.Message}",
                "QuadDir",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    public static void ApplyTheme(string themeKey)
    {
        var theme = Models.ThemeCatalog.Resolve(themeKey, SettingsService?.Current.IsDarkTheme ?? false);
        if (SettingsService is not null)
        {
            SettingsService.Current.ThemeName = theme.Key;
            SettingsService.Current.IsDarkTheme = theme.IsDark;
        }

        var themeUri = new Uri(theme.ResourcePath, UriKind.Relative);
        var dict = new ResourceDictionary { Source = themeUri };

        Current.Resources.MergedDictionaries.Clear();
        Current.Resources.MergedDictionaries.Add(dict);
    }

    public static void ApplyTheme(bool isDark) => ApplyTheme(isDark ? "Dark" : "Light");

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        WriteDiagnosticLog($"UNHANDLED_ERROR: {e.Exception}");
        if (_smokeTestMode)
        {
            e.Handled = true;
            Shutdown(2);
            return;
        }

        MessageBox.Show(
            $"예기치 않은 오류가 발생했습니다:\n{e.Exception.Message}",
            "QuadDir",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }

    private static void WriteDiagnosticLog(string message)
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "QuadDir");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "quaddir.log"), $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}");
        }
        catch
        {
            // Never throw from logging
        }
    }
}
