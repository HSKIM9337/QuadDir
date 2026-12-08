using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using QuadDir.Services;

namespace QuadDir.Controls;

public partial class FolderTreePanel : UserControl
{
    private const string DummyTag = "__DUMMY__";

    public event Action<string>? FolderSelected;

    public FolderTreePanel()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            if (DirectoryTree.Items.Count == 0)
            {
                LoadTree();
            }
        };
    }

    public void LoadTree()
    {
        BuildQuickAccess();
        DirectoryTree.Items.Clear();

        foreach (var drive in DriveInfo.GetDrives())
        {
            if (!drive.IsReady) continue;

            var label = string.IsNullOrWhiteSpace(drive.VolumeLabel)
                ? drive.Name.TrimEnd('\\')
                : $"{drive.VolumeLabel} ({drive.Name.TrimEnd('\\')})";

            var meta = IconCacheService.GetDriveMetadata(drive.RootDirectory.FullName);
            var item = CreateTreeItem(label, drive.RootDirectory.FullName, meta.Icon, hasDummyChild: true);
            DirectoryTree.Items.Add(item);
        }
    }

    private void BuildQuickAccess()
    {
        QuickAccessPanel.Children.Clear();
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        (string Name, string Path)[] entries =
        [
            ("바탕 화면", Environment.GetFolderPath(Environment.SpecialFolder.Desktop)),
            ("다운로드", Path.Combine(userProfile, "Downloads")),
            ("문서", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)),
            ("사진", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)),
            ("사용자 폴더", userProfile)
        ];

        var folderIcon = IconCacheService.GetFolderMetadata().Icon;

        foreach (var (name, path) in entries)
        {
            if (!Directory.Exists(path)) continue;

            var btn = new Button
            {
                Style = (Style)FindResource("ToolbarButtonStyle"),
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(4, 3, 4, 3),
                Margin = new Thickness(0, 1, 0, 1),
                Tag = path
            };

            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            if (folderIcon is not null)
            {
                sp.Children.Add(new Image
                {
                    Source = folderIcon,
                    Width = 15,
                    Height = 15,
                    Margin = new Thickness(0, 0, 6, 0)
                });
            }
            sp.Children.Add(new TextBlock
            {
                Text = name,
                VerticalAlignment = VerticalAlignment.Center
            });

            btn.Content = sp;
            btn.Click += (_, _) => FolderSelected?.Invoke(path);
            QuickAccessPanel.Children.Add(btn);
        }
    }

    private TreeViewItem CreateTreeItem(string text, string fullPath, ImageSource? icon, bool hasDummyChild)
    {
        var header = new StackPanel { Orientation = Orientation.Horizontal };
        if (icon is not null)
        {
            header.Children.Add(new Image
            {
                Source = icon,
                Width = 15,
                Height = 15,
                Margin = new Thickness(0, 0, 5, 0)
            });
        }
        header.Children.Add(new TextBlock
        {
            Text = text,
            VerticalAlignment = VerticalAlignment.Center
        });

        var item = new TreeViewItem
        {
            Header = header,
            Tag = fullPath
        };

        if (hasDummyChild)
        {
            item.Items.Add(new TreeViewItem { Header = "...", Tag = DummyTag });
            item.Expanded += TreeItem_Expanded;
        }

        return item;
    }

    private void TreeItem_Expanded(object sender, RoutedEventArgs e)
    {
        if (sender is not TreeViewItem item) return;
        if (item.Items.Count == 1 && item.Items[0] is TreeViewItem dummy && Equals(dummy.Tag, DummyTag))
        {
            item.Items.Clear();
            if (item.Tag is not string path || !Directory.Exists(path)) return;

            bool showHidden = App.SettingsService.Current.ShowHiddenFiles;
            var folderIcon = IconCacheService.GetFolderMetadata().Icon;

            try
            {
                var dirs = Directory.EnumerateDirectories(path)
                    .OrderBy(d => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase);

                foreach (var dir in dirs)
                {
                    try
                    {
                        var info = new DirectoryInfo(dir);
                        var attrs = info.Attributes;
                        if (!showHidden && (attrs.HasFlag(FileAttributes.Hidden) || attrs.HasFlag(FileAttributes.System)))
                            continue;

                        bool hasSubDirs = false;
                        try
                        {
                            hasSubDirs = Directory.EnumerateDirectories(dir).Any();
                        }
                        catch
                        {
                            hasSubDirs = false;
                        }

                        item.Items.Add(CreateTreeItem(info.Name, dir, folderIcon, hasSubDirs));
                    }
                    catch
                    {
                        // Skip inaccessible directory
                    }
                }
            }
            catch
            {
                // Access denied
            }
        }
    }

    private void DirectoryTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is TreeViewItem item && item.Tag is string path && path != DummyTag && Directory.Exists(path))
        {
            FolderSelected?.Invoke(path);
        }
    }

    private void Refresh_Click(object sender, RoutedEventArgs e)
    {
        LoadTree();
    }
}
