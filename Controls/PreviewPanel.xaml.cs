using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using QuadDir.Models;

namespace QuadDir.Controls;

public partial class PreviewPanel : UserControl
{
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".ico", ".tif", ".tiff"
    };

    private static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".md", ".log", ".json", ".xml", ".yaml", ".yml", ".csv", ".tsv", ".ini", ".cfg", ".conf", ".env",
        ".cs", ".csproj", ".xaml", ".sln", ".py", ".js", ".ts", ".tsx", ".jsx", ".html", ".htm", ".css", ".scss",
        ".sql", ".sh", ".ps1", ".bat", ".cmd", ".java", ".kt", ".go", ".rs", ".c", ".cpp", ".h", ".hpp", ".gitignore"
    };

    private const int MaxTextBytes = 256 * 1024;
    private string? _lastPreviewPath;

    public PreviewPanel()
    {
        InitializeComponent();
    }

    public void ShowItem(FileSystemItem? item)
    {
        if (item is null || item.IsParentLink)
        {
            Clear();
            return;
        }

        if (string.Equals(_lastPreviewPath, item.FullPath, StringComparison.OrdinalIgnoreCase))
            return;

        _lastPreviewPath = item.FullPath;
        FileNameText.Text = item.Name;

        ImageScroll.Visibility = Visibility.Collapsed;
        TextPreviewBox.Visibility = Visibility.Collapsed;
        PlaceholderText.Visibility = Visibility.Visible;
        PreviewImage.Source = null;
        TextPreviewBox.Text = string.Empty;

        if (item.IsDirectory)
        {
            FileMetaText.Text = $"폴더 · 수정일: {item.ModifiedText}\n{item.FullPath}";
            try
            {
                int dirCount = Directory.EnumerateDirectories(item.FullPath).Count();
                int fileCount = Directory.EnumerateFiles(item.FullPath).Count();
                PlaceholderText.Text = $"폴더 정보\n\n하위 폴더: {dirCount:N0}개\n파일: {fileCount:N0}개";
            }
            catch
            {
                PlaceholderText.Text = "폴더 내용을 읽을 권한이 없습니다.";
            }
            return;
        }

        FileMetaText.Text = $"{item.TypeName} · {item.SizeText} · {item.ModifiedText}";

        if (!File.Exists(item.FullPath))
        {
            PlaceholderText.Text = "파일을 찾을 수 없습니다.";
            return;
        }

        var ext = item.Extension;
        if (ImageExtensions.Contains(ext))
        {
            TryPreviewImage(item.FullPath);
        }
        else if (TextExtensions.Contains(ext) || item.Size <= 64 * 1024 && LooksLikeText(item.FullPath))
        {
            TryPreviewText(item.FullPath);
        }
        else
        {
            PlaceholderText.Text = $"미리보기를 지원하지 않는 형식입니다 ({(string.IsNullOrEmpty(ext) ? "확장자 없음" : ext)}).\n\n더블클릭하여 기본 연결 프로그램으로 열 수 있습니다.";
        }
    }

    public void Clear()
    {
        _lastPreviewPath = null;
        FileNameText.Text = "파일을 선택하면 미리보기가 표시됩니다.";
        FileMetaText.Text = string.Empty;
        PreviewImage.Source = null;
        TextPreviewBox.Text = string.Empty;
        ImageScroll.Visibility = Visibility.Collapsed;
        TextPreviewBox.Visibility = Visibility.Collapsed;
        PlaceholderText.Visibility = Visibility.Visible;
        PlaceholderText.Text = "텍스트, 코드, 로그, 이미지 파일을 안전하게 읽기 전용으로 미리 볼 수 있습니다.";
    }

    private void TryPreviewImage(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.StreamSource = fs;
            bmp.EndInit();
            bmp.Freeze();

            PreviewImage.Source = bmp;
            FileMetaText.Text += $"\n해상도: {bmp.PixelWidth} × {bmp.PixelHeight} px";
            PlaceholderText.Visibility = Visibility.Collapsed;
            ImageScroll.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            PlaceholderText.Text = $"이미지를 불러올 수 없습니다:\n{ex.Message}";
        }
    }

    private void TryPreviewText(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            long len = Math.Min(fs.Length, MaxTextBytes);
            var buffer = new byte[len];
            int read = fs.Read(buffer, 0, (int)len);

            var text = Encoding.UTF8.GetString(buffer, 0, read);
            if (fs.Length > MaxTextBytes)
            {
                text += $"\n\n--- [앞부분 {MaxTextBytes / 1024} KB만 미리 표시됨] ---";
            }

            TextPreviewBox.Text = text;
            PlaceholderText.Visibility = Visibility.Collapsed;
            TextPreviewBox.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            PlaceholderText.Text = $"텍스트를 읽을 수 없습니다:\n{ex.Message}";
        }
    }

    private static bool LooksLikeText(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            int sampleLen = (int)Math.Min(fs.Length, 1024);
            if (sampleLen == 0) return true;
            var buf = new byte[sampleLen];
            int read = fs.Read(buf, 0, sampleLen);
            for (int i = 0; i < read; i++)
            {
                if (buf[i] == 0) return false;
            }
            return true;
        }
        catch
        {
            return false;
        }
    }
}
