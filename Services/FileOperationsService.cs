using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using QuadDir.Native;

namespace QuadDir.Services;

/// <summary>
/// Handles all Windows file operations safely via native Win32 Shell APIs and standard Clipboard formats
/// so QuadDir interoperates seamlessly with Windows Explorer.
/// </summary>
public static class FileOperationsService
{
    private const string PreferredDropEffectFormat = "Preferred DropEffect";

    public static void OpenWithDefaultApp(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"열 수 없습니다:\n{path}\n\n{ex.Message}", "QuadDir", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    public static void OpenInExplorer(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                Process.Start("explorer.exe", $"/select,\"{path}\"");
            }
            else if (Directory.Exists(path))
            {
                Process.Start("explorer.exe", $"\"{path}\"");
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Windows 탐색기를 열 수 없습니다:\n{ex.Message}", "QuadDir", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    public static void OpenTerminalHere(string directoryPath)
    {
        if (!Directory.Exists(directoryPath)) return;
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoExit -Command \"Set-Location -LiteralPath '{directoryPath.Replace("'", "''")}'\"",
                WorkingDirectory = directoryPath,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"PowerShell을 실행할 수 없습니다:\n{ex.Message}", "QuadDir", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    public static void ShowProperties(string path, Window? owner)
    {
        var hwnd = owner is null ? IntPtr.Zero : new WindowInteropHelper(owner).Handle;
        ShellInterop.ShowFileProperties(path, hwnd);
    }

    public static void CopyToClipboard(IEnumerable<string> paths, bool isCut)
    {
        var list = paths.Where(p => File.Exists(p) || Directory.Exists(p)).ToArray();
        if (list.Length == 0) return;

        var data = new DataObject();
        var dropList = new StringCollection();
        dropList.AddRange(list);
        data.SetFileDropList(dropList);

        var effectBytes = BitConverter.GetBytes((int)(isCut ? DragDropEffects.Move : DragDropEffects.Copy));
        data.SetData(PreferredDropEffectFormat, new MemoryStream(effectBytes));

        Clipboard.SetDataObject(data, true);
    }

    public static (string[] Paths, bool IsMove) ReadClipboardFiles()
    {
        try
        {
            if (!Clipboard.ContainsFileDropList())
                return ([], false);

            var dropList = Clipboard.GetFileDropList();
            var paths = new List<string>(dropList.Count);
            foreach (var item in dropList)
            {
                if (!string.IsNullOrWhiteSpace(item))
                    paths.Add(item);
            }

            bool isMove = false;
            var dataObj = Clipboard.GetDataObject();
            if (dataObj?.GetDataPresent(PreferredDropEffectFormat) == true)
            {
                if (dataObj.GetData(PreferredDropEffectFormat) is MemoryStream ms && ms.Length >= 4)
                {
                    var bytes = new byte[4];
                    ms.Position = 0;
                    _ = ms.Read(bytes, 0, 4);
                    var effect = (DragDropEffects)BitConverter.ToInt32(bytes, 0);
                    isMove = (effect & DragDropEffects.Move) == DragDropEffects.Move;
                }
            }

            return (paths.ToArray(), isMove);
        }
        catch
        {
            return ([], false);
        }
    }

    public static Task<bool> CopyOrMoveAsync(
        IEnumerable<string> sourcePaths,
        string destinationDir,
        bool isMove,
        Window? owner)
    {
        var validSources = sourcePaths
            .Where(p => !string.IsNullOrWhiteSpace(p) && (File.Exists(p) || Directory.Exists(p)))
            .ToArray();

        if (validSources.Length == 0 || !Directory.Exists(destinationDir))
            return Task.FromResult(false);

        // Guard against dropping a folder into itself or a descendant
        foreach (var src in validSources)
        {
            if (Directory.Exists(src) && IsSameOrSubPath(src, destinationDir))
            {
                MessageBox.Show(
                    $"폴더를 자기 자신 또는 하위 폴더로 이동/복사할 수 없습니다:\n{src}",
                    "QuadDir",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return Task.FromResult(false);
            }
        }

        // If copying into the same directory, generate "- 복사본" names gracefully instead of erroring
        var hwnd = owner is null ? IntPtr.Zero : new WindowInteropHelper(owner).Handle;

        return Task.Run(() =>
        {
            if (!isMove)
            {
                var sameDirSources = validSources
                    .Where(s => string.Equals(
                        Path.GetDirectoryName(s.TrimEnd('\\')),
                        destinationDir.TrimEnd('\\'),
                        StringComparison.OrdinalIgnoreCase))
                    .ToArray();

                if (sameDirSources.Length == validSources.Length)
                {
                    foreach (var src in sameDirSources)
                    {
                        var copyTarget = GetUniqueCopyPath(src, destinationDir);
                        ShellInterop.PerformFileOperation(
                            ShellInterop.FO_COPY,
                            [src],
                            copyTarget,
                            ShellInterop.FOF_ALLOWUNDO | ShellInterop.FOF_NOCONFIRMMKDIR,
                            hwnd);
                    }
                    return true;
                }
            }

            var func = isMove ? ShellInterop.FO_MOVE : ShellInterop.FO_COPY;
            var flags = (ushort)(ShellInterop.FOF_ALLOWUNDO | ShellInterop.FOF_NOCONFIRMMKDIR);
            int code = ShellInterop.PerformFileOperation(func, validSources, destinationDir, flags, hwnd);
            return code == 0;
        });
    }

    public static Task<bool> DeleteAsync(IEnumerable<string> paths, bool permanent, Window? owner)
    {
        var valid = paths.Where(p => File.Exists(p) || Directory.Exists(p)).ToArray();
        if (valid.Length == 0) return Task.FromResult(false);

        var hwnd = owner is null ? IntPtr.Zero : new WindowInteropHelper(owner).Handle;

        return Task.Run(() =>
        {
            ushort flags = permanent
                ? (ushort)0
                : (ushort)(ShellInterop.FOF_ALLOWUNDO | ShellInterop.FOF_WANTNUKEWARNING);

            int code = ShellInterop.PerformFileOperation(
                ShellInterop.FO_DELETE,
                valid,
                null,
                flags,
                hwnd);
            return code == 0;
        });
    }

    public static bool Rename(string fullPath, string newName, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(newName))
        {
            error = "이름을 입력해 주세요.";
            return false;
        }

        if (newName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            error = "파일 이름에 사용할 수 없는 문자가 포함되어 있습니다.";
            return false;
        }

        var parent = Path.GetDirectoryName(fullPath.TrimEnd('\\'));
        if (string.IsNullOrEmpty(parent))
        {
            error = "상위 경로를 찾을 수 없습니다.";
            return false;
        }

        var newPath = Path.Combine(parent, newName);
        if (string.Equals(fullPath, newPath, StringComparison.Ordinal))
            return true;

        try
        {
            if (Directory.Exists(fullPath))
            {
                if (string.Equals(fullPath, newPath, StringComparison.OrdinalIgnoreCase))
                {
                    var temp = Path.Combine(parent, "__quaddir_tmp_" + Guid.NewGuid().ToString("N"));
                    Directory.Move(fullPath, temp);
                    Directory.Move(temp, newPath);
                }
                else
                {
                    Directory.Move(fullPath, newPath);
                }
            }
            else if (File.Exists(fullPath))
            {
                if (string.Equals(fullPath, newPath, StringComparison.OrdinalIgnoreCase))
                {
                    var temp = Path.Combine(parent, "__quaddir_tmp_" + Guid.NewGuid().ToString("N"));
                    File.Move(fullPath, temp);
                    File.Move(temp, newPath);
                }
                else
                {
                    File.Move(fullPath, newPath);
                }
            }
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    public static bool CreateFolder(string parentDir, string folderName, out string? createdPath, out string? error)
    {
        createdPath = null;
        error = null;

        if (string.IsNullOrWhiteSpace(folderName) || folderName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            error = "올바른 폴더 이름을 입력해 주세요.";
            return false;
        }

        try
        {
            var path = Path.Combine(parentDir, folderName);
            Directory.CreateDirectory(path);
            createdPath = path;
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    public static bool CreateEmptyFile(string parentDir, string fileName, out string? createdPath, out string? error)
    {
        createdPath = null;
        error = null;

        if (string.IsNullOrWhiteSpace(fileName) || fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            error = "올바른 파일 이름을 입력해 주세요.";
            return false;
        }

        try
        {
            var path = Path.Combine(parentDir, fileName);
            if (File.Exists(path))
            {
                error = "같은 이름의 파일이 이미 존재합니다.";
                return false;
            }
            using (File.Create(path)) { }
            createdPath = path;
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    public static bool IsSameOrSubPath(string basePath, string candidatePath)
    {
        var baseFull = Path.GetFullPath(basePath).TrimEnd('\\') + "\\";
        var candFull = Path.GetFullPath(candidatePath).TrimEnd('\\') + "\\";
        return candFull.StartsWith(baseFull, StringComparison.OrdinalIgnoreCase);
    }

    public static bool AreSameVolume(string pathA, string pathB)
    {
        try
        {
            var rootA = Path.GetPathRoot(Path.GetFullPath(pathA));
            var rootB = Path.GetPathRoot(Path.GetFullPath(pathB));
            return string.Equals(rootA, rootB, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static string GetUniqueCopyPath(string sourcePath, string destDir)
    {
        var isDir = Directory.Exists(sourcePath);
        var name = isDir
            ? Path.GetFileName(sourcePath.TrimEnd('\\'))
            : Path.GetFileNameWithoutExtension(sourcePath);
        var ext = isDir ? string.Empty : Path.GetExtension(sourcePath);

        string candidate = Path.Combine(destDir, $"{name} - 복사본{ext}");
        int counter = 2;
        while (File.Exists(candidate) || Directory.Exists(candidate))
        {
            candidate = Path.Combine(destDir, $"{name} - 복사본 ({counter}){ext}");
            counter++;
        }
        return candidate;
    }
}
