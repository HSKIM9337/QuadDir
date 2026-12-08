using System.Windows.Media;

namespace QuadDir.Models;

public sealed class FileSystemItem
{
    public string Name { get; init; } = string.Empty;
    public string FullPath { get; init; } = string.Empty;
    public bool IsDirectory { get; init; }
    public bool IsParentLink { get; init; }
    public bool IsHidden { get; init; }
    public bool IsSystem { get; init; }
    public long Size { get; init; }
    public DateTime LastWriteTime { get; init; }
    public string Extension { get; init; } = string.Empty;
    public string TypeName { get; init; } = string.Empty;
    public ImageSource? Icon { get; init; }
    public Brush? CustomForeground { get; set; }

    public string SizeText => IsParentLink
        ? string.Empty
        : IsDirectory
            ? "<폴더>"
            : FormatBytes(Size);

    public string ModifiedText => IsParentLink || LastWriteTime == DateTime.MinValue
        ? string.Empty
        : LastWriteTime.ToString("yyyy-MM-dd HH:mm");

    public double ItemOpacity => IsHidden || IsSystem ? 0.58 : 1.0;

    public static string FormatBytes(long bytes)
    {
        if (bytes < 0) return string.Empty;
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        int unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return unit == 0 ? $"{value:0} {units[unit]}" : $"{value:0.#} {units[unit]}";
    }
}
