using System.Windows.Media;
using QuadDir.Models;

namespace QuadDir.Services;

/// <summary>
/// Provides Q-Dir-style file extension color coding with Light/Dark theme awareness.
/// </summary>
public static class ColorCodingService
{
    private static readonly Dictionary<string, Brush> BrushCache = new(StringComparer.OrdinalIgnoreCase);

    public static List<ColorRule> CreateDefaultRules() =>
    [
        new() { Label = "문서 (Office / PDF)", Extensions = ".pdf,.doc,.docx,.xls,.xlsx,.ppt,.pptx,.hwp,.hwpx,.csv", LightColorHex = "#1D4ED8", DarkColorHex = "#60A5FA" },
        new() { Label = "압축 파일", Extensions = ".zip,.7z,.rar,.tar,.gz,.bz2,.xz,.alz,.egg", LightColorHex = "#7C3AED", DarkColorHex = "#C084FC" },
        new() { Label = "이미지", Extensions = ".png,.jpg,.jpeg,.gif,.bmp,.webp,.svg,.ico,.tif,.tiff", LightColorHex = "#0F766E", DarkColorHex = "#2DD4BF" },
        new() { Label = "영상 / 오디오", Extensions = ".mp4,.mkv,.avi,.mov,.wmv,.mp3,.wav,.flac,.m4a", LightColorHex = "#B45309", DarkColorHex = "#FBBF24" },
        new() { Label = "실행 / 스크립트", Extensions = ".exe,.msi,.bat,.cmd,.ps1,.vbs,.sh,.dll", LightColorHex = "#DC2626", DarkColorHex = "#F87171" },
        new() { Label = "소스코드 / 설정", Extensions = ".cs,.py,.js,.ts,.tsx,.jsx,.java,.go,.rs,.cpp,.c,.h,.html,.css,.json,.xml,.yaml,.yml,.md,.sql,.txt,.log", LightColorHex = "#15803D", DarkColorHex = "#4ADE80" }
    ];

    public static Brush? GetBrushForExtension(string extension, AppSettings settings, bool? overrideEnabled = null)
    {
        bool enabled = overrideEnabled ?? settings.EnableColorCoding;
        if (!enabled || string.IsNullOrEmpty(extension))
            return null;

        var ext = extension.ToLowerInvariant();
        foreach (var rule in settings.ColorRules)
        {
            if (string.IsNullOrWhiteSpace(rule.Extensions)) continue;
            var parts = rule.Extensions.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (var part in parts)
            {
                var normalized = part.StartsWith('.') ? part : "." + part;
                if (string.Equals(normalized, ext, StringComparison.OrdinalIgnoreCase))
                {
                    var hex = settings.IsDarkTheme ? rule.DarkColorHex : rule.LightColorHex;
                    return ParseBrush(hex);
                }
            }
        }

        return null;
    }

    private static Brush? ParseBrush(string hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return null;
        if (BrushCache.TryGetValue(hex, out var cached)) return cached;

        try
        {
            var color = (Color)ColorConverter.ConvertFromString(hex);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            BrushCache[hex] = brush;
            return brush;
        }
        catch
        {
            return null;
        }
    }
}
