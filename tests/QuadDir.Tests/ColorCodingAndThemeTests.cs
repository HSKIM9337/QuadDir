using System.Windows.Media;
using QuadDir.Models;
using QuadDir.Services;
using Xunit;

namespace QuadDir.Tests;

public sealed class ColorCodingAndThemeTests
{
    [Fact]
    public void ColorCoding_ReturnsFrozenThemeAwareBrushForMatchingExtension()
    {
        var settings = new AppSettings
        {
            EnableColorCoding = true,
            IsDarkTheme = false,
            ColorRules = ColorCodingService.CreateDefaultRules()
        };

        var lightBrush = ColorCodingService.GetBrushForExtension(".PDF", settings) as SolidColorBrush;
        Assert.NotNull(lightBrush);
        Assert.True(lightBrush!.IsFrozen);
        Assert.Equal((Color)ColorConverter.ConvertFromString("#1D4ED8"), lightBrush.Color);

        settings.IsDarkTheme = true;
        var darkBrush = ColorCodingService.GetBrushForExtension(".pdf", settings) as SolidColorBrush;
        Assert.NotNull(darkBrush);
        Assert.True(darkBrush!.IsFrozen);
        Assert.Equal((Color)ColorConverter.ConvertFromString("#60A5FA"), darkBrush.Color);
    }

    [Fact]
    public void ColorCoding_RespectsPerPaneOverrideAndGlobalToggle()
    {
        var settings = new AppSettings
        {
            EnableColorCoding = false,
            ColorRules = ColorCodingService.CreateDefaultRules()
        };

        Assert.Null(ColorCodingService.GetBrushForExtension(".cs", settings));
        Assert.NotNull(ColorCodingService.GetBrushForExtension(".cs", settings, overrideEnabled: true));

        settings.EnableColorCoding = true;
        Assert.Null(ColorCodingService.GetBrushForExtension(".cs", settings, overrideEnabled: false));
    }

    [Fact]
    public void ColorCoding_NormalizesMissingLeadingDotAndHandlesInvalidHexSafely()
    {
        var settings = new AppSettings
        {
            EnableColorCoding = true,
            ColorRules =
            [
                new ColorRule { Label = "Custom", Extensions = "log, txt", LightColorHex = "#112233", DarkColorHex = "#445566" },
                new ColorRule { Label = "Broken", Extensions = ".bad", LightColorHex = "not-a-color", DarkColorHex = "not-a-color" }
            ]
        };

        var valid = ColorCodingService.GetBrushForExtension(".log", settings) as SolidColorBrush;
        Assert.NotNull(valid);
        Assert.Equal((Color)ColorConverter.ConvertFromString("#112233"), valid!.Color);
        Assert.Null(ColorCodingService.GetBrushForExtension(".bad", settings));
    }

    [Fact]
    public void ThemeCatalog_ResolvesCaseInsensitiveAndFallbacks()
    {
        Assert.Equal("NordDark", ThemeCatalog.Resolve("norddark").Key);
        Assert.Equal("Light", ThemeCatalog.Resolve("unknown-theme", fallbackDark: false).Key);
        Assert.Equal("Dark", ThemeCatalog.Resolve(null, fallbackDark: true).Key);
    }

    [Fact]
    public void PaneCustomization_CopyVisualsPreservesIdentityFields()
    {
        var source = new PaneCustomization
        {
            Label = "SourceLabel",
            HomePath = @"C:\Source",
            BackgroundHex = "#101010",
            FontSize = 15.0,
            AlternatingRows = true,
            ColorCodingOverride = TriStateOverride.AlwaysOff
        };

        var target = new PaneCustomization
        {
            Label = "Work",
            HomePath = @"D:\Work"
        };

        target.CopyVisualsFrom(source);

        Assert.Equal("Work", target.Label);
        Assert.Equal(@"D:\Work", target.HomePath);
        Assert.Equal("#101010", target.BackgroundHex);
        Assert.Equal(15.0, target.FontSize);
        Assert.True(target.AlternatingRows);
        Assert.Equal(TriStateOverride.AlwaysOff, target.ColorCodingOverride);
    }
}
