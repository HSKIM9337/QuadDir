using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QuadDir.Native;

namespace QuadDir.Services;

public sealed record ShellEntryMetadata(ImageSource? Icon, string TypeName);

/// <summary>
/// Extracts and caches real Windows Shell icons and type names via SHGetFileInfo.
/// Properly frees every HICON to prevent GDI handle leaks.
/// </summary>
public static class IconCacheService
{
    private static readonly ConcurrentDictionary<string, ShellEntryMetadata> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> PerFileIconExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".ico", ".lnk", ".cur", ".ani", ".scr"
    };

    private const int MaxCacheSize = 2000;

    public static ShellEntryMetadata GetFolderMetadata()
    {
        return Cache.GetOrAdd("::FOLDER::", _ => FetchMetadata(
            "folder",
            ShellInterop.FILE_ATTRIBUTE_DIRECTORY,
            ShellInterop.SHGFI_ICON | ShellInterop.SHGFI_SMALLICON | ShellInterop.SHGFI_TYPENAME | ShellInterop.SHGFI_USEFILEATTRIBUTES));
    }

    public static ShellEntryMetadata GetDriveMetadata(string rootPath)
    {
        return Cache.GetOrAdd("::DRIVE::" + rootPath, _ => FetchMetadata(
            rootPath,
            0,
            ShellInterop.SHGFI_ICON | ShellInterop.SHGFI_SMALLICON | ShellInterop.SHGFI_TYPENAME));
    }

    public static ShellEntryMetadata GetFileMetadata(string fullPath, string extension)
    {
        if (Cache.Count > MaxCacheSize)
        {
            Cache.Clear();
        }

        if (!string.IsNullOrEmpty(extension) && PerFileIconExtensions.Contains(extension))
        {
            return Cache.GetOrAdd("::FILE::" + fullPath, _ => FetchMetadata(
                fullPath,
                0,
                ShellInterop.SHGFI_ICON | ShellInterop.SHGFI_SMALLICON | ShellInterop.SHGFI_TYPENAME));
        }

        var extKey = string.IsNullOrEmpty(extension) ? "::NOEXT::" : extension.ToLowerInvariant();
        return Cache.GetOrAdd(extKey, _ =>
        {
            var fakeName = string.IsNullOrEmpty(extension) ? "file" : "file" + extension;
            return FetchMetadata(
                fakeName,
                ShellInterop.FILE_ATTRIBUTE_NORMAL,
                ShellInterop.SHGFI_ICON | ShellInterop.SHGFI_SMALLICON | ShellInterop.SHGFI_TYPENAME | ShellInterop.SHGFI_USEFILEATTRIBUTES);
        });
    }

    private static ShellEntryMetadata FetchMetadata(string path, uint attributes, uint flags)
    {
        var shinfo = new ShellInterop.SHFILEINFO();
        var result = ShellInterop.SHGetFileInfo(
            path,
            attributes,
            ref shinfo,
            (uint)Marshal.SizeOf<ShellInterop.SHFILEINFO>(),
            flags);

        ImageSource? icon = null;
        if (result != IntPtr.Zero && shinfo.hIcon != IntPtr.Zero)
        {
            try
            {
                var bmp = Imaging.CreateBitmapSourceFromHIcon(
                    shinfo.hIcon,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
                bmp.Freeze();
                icon = bmp;
            }
            catch
            {
                icon = null;
            }
            finally
            {
                ShellInterop.DestroyIcon(shinfo.hIcon);
            }
        }

        var typeName = string.IsNullOrWhiteSpace(shinfo.szTypeName)
            ? (attributes == ShellInterop.FILE_ATTRIBUTE_DIRECTORY ? "파일 폴더" : Path.GetExtension(path).TrimStart('.').ToUpperInvariant() + " 파일")
            : shinfo.szTypeName;

        return new ShellEntryMetadata(icon, typeName);
    }
}
