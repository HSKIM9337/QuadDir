using System.Collections.ObjectModel;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using QuadDir.Dialogs;
using QuadDir.Models;
using QuadDir.Native;
using QuadDir.Services;

namespace QuadDir.Controls;

public partial class ExplorerPane : UserControl
{
    private readonly List<PaneTabState> _tabs = [];
    private PaneTabState _activeTab = new();
    private PaneCustomization _customization = new();
    private List<FileSystemItem> _allLoadedItems = [];
    private readonly ObservableCollection<FileSystemItem> _displayedItems = [];

    private FileSystemWatcher? _watcher;
    private readonly DispatcherTimer _watcherDebounce;
    private Point _dragStartPoint;
    private bool _isDragCandidate;
    private bool _isActivePane;
    private bool _isMaximized;
    private bool _suppressFilterEvent;
    private int _loadGeneration;

    public string PaneId { get; private set; } = string.Empty;
    public int PaneIndex { get; private set; }
    public string CurrentPath => _activeTab.CurrentPath;
    public PaneCustomization Customization => _customization;

    public event Action<ExplorerPane>? Activated;
    public event Action<ExplorerPane>? MaximizeRequested;
    public event Action<ExplorerPane, SplitOrientation>? SplitRequested;
    public event Action<ExplorerPane>? ClosePaneRequested;
    public event Action<FileSystemItem?>? SelectedItemChanged;
    public event Action<string>? FavoriteAddRequested;
    public event Action? FileSystemChangedGlobally;
    public event Action<ExplorerPane>? CustomizationChanged;
    public event Action<PaneCustomization>? ApplyStyleToAllRequested;

    public ExplorerPane()
    {
        InitializeComponent();
        FileListView.ItemsSource = _displayedItems;

        _watcherDebounce = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(260)
        };
        _watcherDebounce.Tick += (_, _) =>
        {
            _watcherDebounce.Stop();
            RefreshCurrentDirectory(preserveSelection: true);
        };

        Unloaded += (_, _) => DisposeWatcher();
    }

    public void Initialize(int paneIndex, PaneSavedState savedState)
    {
        PaneId = string.IsNullOrWhiteSpace(savedState.Id) ? Guid.NewGuid().ToString("N")[..8] : savedState.Id;
        PaneIndex = paneIndex;
        _customization = (savedState.Customization ?? new PaneCustomization()).Clone();

        _tabs.Clear();
        if (savedState.Tabs.Count > 0)
        {
            foreach (var path in savedState.Tabs)
            {
                var valid = Directory.Exists(path) ? path : GetFallbackDirectory();
                _tabs.Add(new PaneTabState { CurrentPath = valid, ViewMode = _customization.DefaultViewMode });
            }
        }
        else
        {
            _tabs.Add(new PaneTabState { CurrentPath = GetFallbackDirectory(), ViewMode = _customization.DefaultViewMode });
        }

        int activeIdx = Math.Clamp(savedState.ActiveTabIndex, 0, _tabs.Count - 1);
        _activeTab = _tabs[activeIdx];
        _activeTab.IsActive = true;

        ApplyCustomizationVisuals();
        ApplyViewMode(_activeTab.ViewMode);
        RebuildDriveBar();
        RebuildTabStrip();
        LoadDirectory(_activeTab.CurrentPath, recordHistory: false);
    }

    public void UpdatePaneNumber(int displayIndex, bool canClose)
    {
        PaneIndex = displayIndex;
        PaneNumberText.Text = string.IsNullOrWhiteSpace(_customization.Label)
            ? (PaneIndex + 1).ToString()
            : $"{PaneIndex + 1} · {_customization.Label}";
        ClosePaneButton.Visibility = canClose ? Visibility.Visible : Visibility.Collapsed;
    }

    public void Cleanup()
    {
        DisposeWatcher();
    }

    public PaneSavedState CaptureState() => new()
    {
        Id = PaneId,
        Tabs = _tabs.Select(t => t.CurrentPath).ToList(),
        ActiveTabIndex = Math.Max(0, _tabs.IndexOf(_activeTab)),
        Customization = _customization.Clone()
    };

    public void ApplySettingsVisuals()
    {
        ApplyCustomizationVisuals();
        RebuildTabStrip();
        RefreshCurrentDirectory(preserveSelection: true);
    }

    public void ApplyCopiedStyle(PaneCustomization source)
    {
        _customization.CopyVisualsFrom(source);
        _activeTab.ViewMode = _customization.DefaultViewMode;
        ApplyViewMode(_activeTab.ViewMode);
        ApplySettingsVisuals();
    }

    public void OpenCustomizeDialog()
    {
        var dlg = new PaneCustomizeDialog(PaneIndex, _activeTab.CurrentPath, _customization)
        {
            Owner = Window.GetWindow(this)
        };
        if (dlg.ShowDialog() == true)
        {
            _customization = dlg.Result;
            _activeTab.ViewMode = _customization.DefaultViewMode;
            ApplyViewMode(_activeTab.ViewMode);
            ApplySettingsVisuals();

            if (dlg.ApplyVisualsToAllPanes)
            {
                ApplyStyleToAllRequested?.Invoke(_customization);
            }
            CustomizationChanged?.Invoke(this);
        }
    }

    public void SetActivePane(bool isActive)
    {
        _isActivePane = isActive;
        UpdateActiveVisuals();
    }

    public void SetMaximizedState(bool maximized)
    {
        _isMaximized = maximized;
        MaximizeButton.Content = maximized ? "❐" : "□";
        MaximizeButton.ToolTip = maximized ? "이전 다중 레이아웃으로 복원" : "이 패널 최대화";
    }

    private void ApplyCustomizationVisuals()
    {
        var bgBrush = PaneCustomizeDialog.TryParseBrush(_customization.BackgroundHex)
            ?? (Brush)FindResource("PaneBgBrush");
        var textBrush = PaneCustomizeDialog.TryParseBrush(_customization.TextHex)
            ?? (Brush)FindResource("TextPrimaryBrush");

        Resources["PaneTextBrush"] = textBrush;
        Resources["PaneAltRowBrush"] = _customization.AlternatingRows
            ? PaneCustomizeDialog.CreateSubtleStripeBrush(bgBrush)
            : Brushes.Transparent;

        OuterBorder.Background = bgBrush;
        DriveBarBorder.Background = bgBrush;
        FileListView.Background = bgBrush;
        FileListView.FontSize = Math.Clamp(_customization.FontSize, 10, 18);
        FileListView.AlternationCount = _customization.AlternatingRows ? 2 : 0;

        PaneNumberText.Text = string.IsNullOrWhiteSpace(_customization.Label)
            ? (PaneIndex + 1).ToString()
            : $"{PaneIndex + 1} · {_customization.Label}";

        bool showDrive = _customization.DriveBarOverride switch
        {
            TriStateOverride.AlwaysOn => true,
            TriStateOverride.AlwaysOff => false,
            _ => App.SettingsService.Current.ShowDriveBar
        };
        DriveBarBorder.Visibility = showDrive ? Visibility.Visible : Visibility.Collapsed;

        bool hasHome = !string.IsNullOrWhiteSpace(_customization.HomePath);
        HomeButton.Visibility = hasHome ? Visibility.Visible : Visibility.Collapsed;
        HomeButton.ToolTip = hasHome ? $"홈 폴더로 이동: {_customization.HomePath}" : "패널 홈 폴더로 이동";

        SyncVisibleColumns();
        UpdateActiveVisuals();
    }

    private void SyncVisibleColumns()
    {
        DetailsGridView.Columns.Clear();
        DetailsGridView.Columns.Add(NameColumn);
        if (_customization.ShowSizeColumn) DetailsGridView.Columns.Add(SizeColumn);
        if (_customization.ShowTypeColumn) DetailsGridView.Columns.Add(TypeColumn);
        if (_customization.ShowDateColumn) DetailsGridView.Columns.Add(DateColumn);
    }

    private void UpdateActiveVisuals()
    {
        var customAccent = PaneCustomizeDialog.TryParseBrush(_customization.AccentHex);
        var customHeader = PaneCustomizeDialog.TryParseBrush(_customization.HeaderHex);

        if (customAccent is SolidColorBrush accentScb)
        {
            if (_isActivePane)
            {
                OuterBorder.BorderBrush = accentScb;
                OuterBorder.BorderThickness = new Thickness(2);
            }
            else
            {
                var c = accentScb.Color;
                var soft = new SolidColorBrush(Color.FromArgb(115, c.R, c.G, c.B));
                soft.Freeze();
                OuterBorder.BorderBrush = soft;
                OuterBorder.BorderThickness = new Thickness(1.5);
            }

            PaneBadge.Background = accentScb;
            PaneNumberText.Foreground = Brushes.White;
        }
        else
        {
            OuterBorder.BorderBrush = (Brush)FindResource(_isActivePane ? "PaneActiveBorderBrush" : "PaneBorderBrush");
            OuterBorder.BorderThickness = new Thickness(_isActivePane ? 2 : 1.5);
            PaneBadge.Background = (Brush)FindResource(_isActivePane ? "AccentBrush" : "TabInactiveBgBrush");
            PaneNumberText.Foreground = _isActivePane
                ? Brushes.White
                : (Brush)FindResource("TextSecondaryBrush");
        }

        HeaderBorder.Background = customHeader
            ?? (Brush)FindResource(_isActivePane ? "PaneActiveHeaderBgBrush" : "PaneHeaderBgBrush");
    }

    public void FocusFileList()
    {
        FileListView.Focus();
        if (FileListView.SelectedIndex < 0 && FileListView.Items.Count > 0)
        {
            FileListView.SelectedIndex = 0;
        }
    }

    public void FocusAddressBar()
    {
        AddressTextBox.Focus();
        AddressTextBox.SelectAll();
    }

    public void FocusFilterBox()
    {
        FilterTextBox.Focus();
        FilterTextBox.SelectAll();
    }

    public void RebuildDriveBar()
    {
        DriveButtonsPanel.Children.Clear();
        foreach (var drive in DriveInfo.GetDrives())
        {
            if (!drive.IsReady) continue;

            var name = drive.Name.TrimEnd('\\');
            var label = string.IsNullOrWhiteSpace(drive.VolumeLabel) ? drive.DriveType.ToString() : drive.VolumeLabel;
            var tooltip = $"{label} ({name}) — 여유 {FileSystemItem.FormatBytes(drive.AvailableFreeSpace)} / 전체 {FileSystemItem.FormatBytes(drive.TotalSize)}";

            var btn = new Button
            {
                Content = name,
                ToolTip = tooltip,
                Style = (Style)FindResource("DriveButtonStyle"),
                Tag = drive.RootDirectory.FullName
            };
            btn.Click += (_, _) => NavigateTo(drive.RootDirectory.FullName);
            DriveButtonsPanel.Children.Add(btn);
        }
    }

    private void RebuildTabStrip()
    {
        TabStripPanel.Children.Clear();
        var customAccent = PaneCustomizeDialog.TryParseBrush(_customization.AccentHex);
        foreach (var tab in _tabs)
        {
            bool isSelected = ReferenceEquals(tab, _activeTab);

            var border = new Border
            {
                Background = (Brush)FindResource(isSelected ? "TabActiveBgBrush" : "TabInactiveBgBrush"),
                BorderBrush = isSelected
                    ? (customAccent ?? (Brush)FindResource("AccentBrush"))
                    : (Brush)FindResource("PaneBorderBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(7, 2, 4, 2),
                Margin = new Thickness(0, 0, 4, 0),
                Cursor = Cursors.Hand,
                ToolTip = tab.CurrentPath
            };

            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new TextBlock
            {
                Text = tab.Title,
                MaxWidth = 135,
                TextTrimming = TextTrimming.CharacterEllipsis,
                FontWeight = isSelected ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = (Brush)FindResource(isSelected ? "TextPrimaryBrush" : "TextSecondaryBrush"),
                VerticalAlignment = VerticalAlignment.Center
            });

            if (_tabs.Count > 1)
            {
                var closeBtn = new Button
                {
                    Content = "×",
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Foreground = (Brush)FindResource("TextSecondaryBrush"),
                    Padding = new Thickness(4, 0, 2, 0),
                    Margin = new Thickness(4, 0, 0, 0),
                    Cursor = Cursors.Hand,
                    FontSize = 11
                };
                closeBtn.Click += (_, e) =>
                {
                    e.Handled = true;
                    CloseTab(tab);
                };
                row.Children.Add(closeBtn);
            }

            border.Child = row;
            border.MouseDown += (_, e) =>
            {
                if (e.ChangedButton == MouseButton.Middle)
                {
                    e.Handled = true;
                    CloseTab(tab);
                }
                else if (e.ChangedButton == MouseButton.Left)
                {
                    SwitchToTab(tab);
                }
            };

            TabStripPanel.Children.Add(border);
        }
    }

    public void AddNewTab(string? path = null)
    {
        var target = !string.IsNullOrWhiteSpace(path) && Directory.Exists(path)
            ? path
            : _activeTab.CurrentPath;

        var newTab = new PaneTabState { CurrentPath = target, ViewMode = _customization.DefaultViewMode };
        _tabs.Add(newTab);
        SwitchToTab(newTab);
    }

    public void CloseActiveTab()
    {
        CloseTab(_activeTab);
    }

    public void CycleTab(bool forward = true)
    {
        if (_tabs.Count <= 1) return;
        int idx = _tabs.IndexOf(_activeTab);
        int next = forward ? (idx + 1) % _tabs.Count : (idx - 1 + _tabs.Count) % _tabs.Count;
        SwitchToTab(_tabs[next]);
    }

    private void CloseTab(PaneTabState tab)
    {
        if (_tabs.Count <= 1) return;
        int idx = _tabs.IndexOf(tab);
        if (idx < 0) return;

        _tabs.RemoveAt(idx);
        if (ReferenceEquals(tab, _activeTab))
        {
            _activeTab = _tabs[Math.Clamp(idx, 0, _tabs.Count - 1)];
            _activeTab.IsActive = true;
            SyncTabControlsToUI();
            LoadDirectory(_activeTab.CurrentPath, recordHistory: false);
        }
        RebuildTabStrip();
    }

    private void SwitchToTab(PaneTabState tab)
    {
        if (ReferenceEquals(tab, _activeTab)) return;
        _activeTab.IsActive = false;
        _activeTab = tab;
        _activeTab.IsActive = true;
        SyncTabControlsToUI();
        RebuildTabStrip();
        LoadDirectory(_activeTab.CurrentPath, recordHistory: false);
    }

    private void SyncTabControlsToUI()
    {
        _suppressFilterEvent = true;
        FilterTextBox.Text = _activeTab.FilterText;
        UpdateFilterVisuals();
        _suppressFilterEvent = false;
        ApplyViewMode(_activeTab.ViewMode);
    }

    public void NavigateTo(string rawPath)
    {
        if (string.IsNullOrWhiteSpace(rawPath)) return;

        var expanded = Environment.ExpandEnvironmentVariables(rawPath.Trim());
        if (File.Exists(expanded))
        {
            var dir = Path.GetDirectoryName(expanded);
            if (!string.IsNullOrEmpty(dir)) expanded = dir;
        }

        if (!Directory.Exists(expanded))
        {
            MessageBox.Show($"경로를 찾을 수 없습니다:\n{expanded}", "QuadDir", MessageBoxButton.OK, MessageBoxImage.Warning);
            AddressTextBox.Text = _activeTab.CurrentPath;
            return;
        }

        LoadDirectory(expanded, recordHistory: true);
    }

    public void GoBack()
    {
        if (_activeTab.BackHistory.Count == 0) return;
        var prev = _activeTab.BackHistory.Pop();
        if (!string.IsNullOrEmpty(_activeTab.CurrentPath))
            _activeTab.ForwardHistory.Push(_activeTab.CurrentPath);
        LoadDirectory(prev, recordHistory: false);
    }

    public void GoForward()
    {
        if (_activeTab.ForwardHistory.Count == 0) return;
        var next = _activeTab.ForwardHistory.Pop();
        if (!string.IsNullOrEmpty(_activeTab.CurrentPath))
            _activeTab.BackHistory.Push(_activeTab.CurrentPath);
        LoadDirectory(next, recordHistory: false);
    }

    public void GoUp()
    {
        try
        {
            var parent = Directory.GetParent(_activeTab.CurrentPath);
            if (parent is not null)
            {
                LoadDirectory(parent.FullName, recordHistory: true);
            }
        }
        catch
        {
            // Already at root
        }
    }

    public void RefreshCurrentDirectory(bool preserveSelection = false)
    {
        if (string.IsNullOrWhiteSpace(_activeTab.CurrentPath)) return;
        string[] selectedPaths = preserveSelection
            ? GetSelectedItems(includeParent: false).Select(i => i.FullPath).ToArray()
            : [];

        LoadDirectory(_activeTab.CurrentPath, recordHistory: false, pathsToReselect: selectedPaths);
    }

    private async void LoadDirectory(string path, bool recordHistory, string[]? pathsToReselect = null)
    {
        var normalized = NormalizeDirectoryPath(path);
        if (recordHistory &&
            !string.IsNullOrEmpty(_activeTab.CurrentPath) &&
            !string.Equals(_activeTab.CurrentPath, normalized, StringComparison.OrdinalIgnoreCase))
        {
            _activeTab.BackHistory.Push(_activeTab.CurrentPath);
            _activeTab.ForwardHistory.Clear();
        }

        _activeTab.CurrentPath = normalized;
        AddressTextBox.Text = normalized;
        BackButton.IsEnabled = _activeTab.BackHistory.Count > 0;
        ForwardButton.IsEnabled = _activeTab.ForwardHistory.Count > 0;
        UpButton.IsEnabled = Directory.GetParent(normalized) is not null;
        RebuildTabStrip();
        SetupWatcher(normalized);

        int gen = Interlocked.Increment(ref _loadGeneration);
        var settings = App.SettingsService.Current;
        bool showHidden = _customization.HiddenFilesOverride switch
        {
            TriStateOverride.AlwaysOn => true,
            TriStateOverride.AlwaysOff => false,
            _ => settings.ShowHiddenFiles
        };
        bool enableColorCoding = _customization.ColorCodingOverride switch
        {
            TriStateOverride.AlwaysOn => true,
            TriStateOverride.AlwaysOff => false,
            _ => settings.EnableColorCoding
        };

        var result = await Task.Run(() => EnumerateDirectoryEntries(normalized, showHidden, enableColorCoding, settings));

        if (gen != _loadGeneration) return;

        _allLoadedItems = result.Items;
        ApplyFilterAndSort();

        if (!string.IsNullOrEmpty(result.ErrorMessage))
        {
            EmptyOverlayText.Text = result.ErrorMessage;
            EmptyOverlayText.Visibility = Visibility.Visible;
        }
        else if (_displayedItems.Count == 0 || (_displayedItems.Count == 1 && _displayedItems[0].IsParentLink))
        {
            EmptyOverlayText.Text = string.IsNullOrWhiteSpace(_activeTab.FilterText)
                ? "이 폴더는 비어 있습니다."
                : $"'{_activeTab.FilterText}'와 일치하는 항목이 없습니다.";
            EmptyOverlayText.Visibility = Visibility.Visible;
        }
        else
        {
            EmptyOverlayText.Visibility = Visibility.Collapsed;
        }

        if (pathsToReselect is { Length: > 0 })
        {
            var set = new HashSet<string>(pathsToReselect, StringComparer.OrdinalIgnoreCase);
            foreach (var item in _displayedItems)
            {
                if (set.Contains(item.FullPath))
                    FileListView.SelectedItems.Add(item);
            }
        }

        UpdateStatusBar();
    }

    private static (List<FileSystemItem> Items, string? ErrorMessage) EnumerateDirectoryEntries(
        string directoryPath,
        bool showHidden,
        bool enableColorCoding,
        AppSettings settings)
    {
        var items = new List<FileSystemItem>();
        try
        {
            var dirInfo = new DirectoryInfo(directoryPath);
            if (!dirInfo.Exists)
                return (items, "폴더가 존재하지 않습니다.");

            var folderMeta = IconCacheService.GetFolderMetadata();

            foreach (var entry in dirInfo.EnumerateFileSystemInfos())
            {
                try
                {
                    var attrs = entry.Attributes;
                    bool isHidden = attrs.HasFlag(FileAttributes.Hidden);
                    bool isSystem = attrs.HasFlag(FileAttributes.System);
                    if (!showHidden && (isHidden || isSystem))
                        continue;

                    if (entry is DirectoryInfo subDir)
                    {
                        items.Add(new FileSystemItem
                        {
                            Name = subDir.Name,
                            FullPath = subDir.FullName,
                            IsDirectory = true,
                            IsHidden = isHidden,
                            IsSystem = isSystem,
                            LastWriteTime = subDir.LastWriteTime,
                            TypeName = folderMeta.TypeName,
                            Icon = folderMeta.Icon
                        });
                    }
                    else if (entry is FileInfo file)
                    {
                        var ext = file.Extension;
                        var meta = IconCacheService.GetFileMetadata(file.FullName, ext);
                        var colorBrush = ColorCodingService.GetBrushForExtension(ext, settings, enableColorCoding);

                        items.Add(new FileSystemItem
                        {
                            Name = file.Name,
                            FullPath = file.FullName,
                            IsDirectory = false,
                            IsHidden = isHidden,
                            IsSystem = isSystem,
                            Size = file.Length,
                            LastWriteTime = file.LastWriteTime,
                            Extension = ext,
                            TypeName = meta.TypeName,
                            Icon = meta.Icon,
                            CustomForeground = colorBrush
                        });
                    }
                }
                catch
                {
                    // Skip unreadable single entry
                }
            }

            return (items, null);
        }
        catch (UnauthorizedAccessException)
        {
            return (items, "이 폴더에 접근할 권한이 없습니다.");
        }
        catch (Exception ex)
        {
            return (items, $"폴더를 읽을 수 없습니다:\n{ex.Message}");
        }
    }

    private void ApplyFilterAndSort()
    {
        IEnumerable<FileSystemItem> query = _allLoadedItems;
        var filter = _activeTab.FilterText?.Trim();

        if (!string.IsNullOrEmpty(filter))
        {
            if (filter.Contains('*') || filter.Contains('?'))
            {
                var pattern = "^" + Regex.Escape(filter).Replace("\\*", ".*").Replace("\\?", ".") + "$";
                var regex = new Regex(pattern, RegexOptions.IgnoreCase);
                query = query.Where(i => regex.IsMatch(i.Name));
            }
            else
            {
                query = query.Where(i => i.Name.Contains(filter, StringComparison.OrdinalIgnoreCase));
            }
        }

        var sorted = query.ToList();
        sorted.Sort(CompareItems);

        _displayedItems.Clear();

        var parent = Directory.GetParent(_activeTab.CurrentPath);
        if (parent is not null)
        {
            _displayedItems.Add(new FileSystemItem
            {
                Name = "..",
                FullPath = parent.FullName,
                IsDirectory = true,
                IsParentLink = true,
                TypeName = "상위 폴더",
                Icon = IconCacheService.GetFolderMetadata().Icon
            });
        }

        foreach (var item in sorted)
            _displayedItems.Add(item);

        UpdateSortHeaderIndicators();
    }

    private int CompareItems(FileSystemItem a, FileSystemItem b)
    {
        // Always group directories before files (classic Q-Dir / Explorer behavior)
        if (a.IsDirectory != b.IsDirectory)
            return a.IsDirectory ? -1 : 1;

        int cmp = _activeTab.SortField switch
        {
            SortField.Size => a.Size.CompareTo(b.Size),
            SortField.Type => string.Compare(a.TypeName, b.TypeName, StringComparison.CurrentCultureIgnoreCase),
            SortField.DateModified => a.LastWriteTime.CompareTo(b.LastWriteTime),
            _ => ShellInterop.StrCmpLogicalW(a.Name, b.Name)
        };

        if (cmp == 0)
            cmp = ShellInterop.StrCmpLogicalW(a.Name, b.Name);

        return _activeTab.SortAscending ? cmp : -cmp;
    }

    private void UpdateSortHeaderIndicators()
    {
        string arrow = _activeTab.SortAscending ? " ▲" : " ▼";
        foreach (var col in DetailsGridView.Columns)
        {
            if (col.Header is GridViewColumnHeader header && header.Tag is string tag)
            {
                string baseLabel = tag switch
                {
                    "Name" => "이름",
                    "Size" => "크기",
                    "Type" => "유형",
                    "DateModified" => "수정한 날짜",
                    _ => tag
                };

                bool isSorted = tag == _activeTab.SortField.ToString();
                header.Content = isSorted ? baseLabel + arrow : baseLabel;
            }
        }
    }

    private void UpdateStatusBar()
    {
        var realItems = _displayedItems.Where(i => !i.IsParentLink).ToList();
        int folderCount = realItems.Count(i => i.IsDirectory);
        int fileCount = realItems.Count - folderCount;

        var selected = GetSelectedItems(includeParent: false);
        if (selected.Count > 0)
        {
            long selectedBytes = selected.Where(i => !i.IsDirectory).Sum(i => i.Size);
            StatusText.Text = $"{selected.Count:N0}개 선택됨 ({FileSystemItem.FormatBytes(selectedBytes)})  |  총 {realItems.Count:N0}개 (폴더 {folderCount:N0}, 파일 {fileCount:N0})";
        }
        else
        {
            StatusText.Text = $"총 {realItems.Count:N0}개 항목 (폴더 {folderCount:N0}, 파일 {fileCount:N0})";
        }

        try
        {
            var root = Path.GetPathRoot(_activeTab.CurrentPath);
            if (!string.IsNullOrEmpty(root) && !root.StartsWith(@"\\", StringComparison.Ordinal))
            {
                var drive = new DriveInfo(root);
                if (drive.IsReady)
                {
                    DiskSpaceText.Text = $"여유 {FileSystemItem.FormatBytes(drive.AvailableFreeSpace)}";
                    return;
                }
            }
            DiskSpaceText.Text = string.Empty;
        }
        catch
        {
            DiskSpaceText.Text = string.Empty;
        }
    }

    private void SetupWatcher(string path)
    {
        DisposeWatcher();
        if (!Directory.Exists(path)) return;

        try
        {
            _watcher = new FileSystemWatcher(path)
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size | NotifyFilters.LastWrite,
                IncludeSubdirectories = false,
                EnableRaisingEvents = true
            };

            FileSystemEventHandler onChange = (_, _) => TriggerDebouncedRefresh();
            RenamedEventHandler onRename = (_, _) => TriggerDebouncedRefresh();

            _watcher.Created += onChange;
            _watcher.Deleted += onChange;
            _watcher.Changed += onChange;
            _watcher.Renamed += onRename;
        }
        catch
        {
            DisposeWatcher();
        }
    }

    private void TriggerDebouncedRefresh()
    {
        Dispatcher.BeginInvoke(() =>
        {
            _watcherDebounce.Stop();
            _watcherDebounce.Start();
        });
    }

    private void DisposeWatcher()
    {
        if (_watcher is not null)
        {
            _watcher.EnableRaisingEvents = false;
            _watcher.Dispose();
            _watcher = null;
        }
    }

    // --- File Operations (Exposed for MainWindow toolbar / shortcuts too) ---

    public List<FileSystemItem> GetSelectedItems(bool includeParent = false)
    {
        return FileListView.SelectedItems
            .OfType<FileSystemItem>()
            .Where(i => includeParent || !i.IsParentLink)
            .ToList();
    }

    public void OpenSelectedItem()
    {
        var item = FileListView.SelectedItem as FileSystemItem;
        if (item is null) return;

        if (item.IsParentLink)
        {
            GoUp();
        }
        else if (item.IsDirectory)
        {
            LoadDirectory(item.FullPath, recordHistory: true);
        }
        else
        {
            FileOperationsService.OpenWithDefaultApp(item.FullPath);
        }
    }

    public void CopySelected(bool isCut)
    {
        var items = GetSelectedItems();
        if (items.Count == 0) return;
        FileOperationsService.CopyToClipboard(items.Select(i => i.FullPath), isCut);
        StatusText.Text = isCut
            ? $"{items.Count}개 항목을 잘라냈습니다. 대상 패널에서 Ctrl+V로 붙여넣으세요."
            : $"{items.Count}개 항목을 복사했습니다.";
    }

    public async Task PasteFromClipboardAsync()
    {
        var (paths, isMove) = FileOperationsService.ReadClipboardFiles();
        if (paths.Length == 0) return;

        var ok = await FileOperationsService.CopyOrMoveAsync(paths, _activeTab.CurrentPath, isMove, Window.GetWindow(this));
        if (ok)
        {
            FileSystemChangedGlobally?.Invoke();
        }
    }

    public async Task DeleteSelectedAsync(bool permanent)
    {
        var items = GetSelectedItems();
        if (items.Count == 0) return;

        var ok = await FileOperationsService.DeleteAsync(items.Select(i => i.FullPath), permanent, Window.GetWindow(this));
        if (ok)
        {
            FileSystemChangedGlobally?.Invoke();
        }
    }

    public void RenameSelected()
    {
        var items = GetSelectedItems();
        if (items.Count != 1) return;

        var item = items[0];
        var newName = InputDialog.Show(
            Window.GetWindow(this),
            "이름 바꾸기",
            $"'{item.Name}'의 새 이름을 입력하세요:",
            item.Name,
            selectWithoutExtension: !item.IsDirectory);

        if (newName is null || newName == item.Name) return;

        if (!FileOperationsService.Rename(item.FullPath, newName, out var error))
        {
            MessageBox.Show($"이름을 바꿀 수 없습니다:\n{error}", "QuadDir", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        else
        {
            FileSystemChangedGlobally?.Invoke();
        }
    }

    public void CreateNewFolder()
    {
        var name = InputDialog.Show(
            Window.GetWindow(this),
            "새 폴더 만들기",
            "새 폴더 이름을 입력하세요:",
            "새 폴더");

        if (string.IsNullOrWhiteSpace(name)) return;

        if (!FileOperationsService.CreateFolder(_activeTab.CurrentPath, name, out var created, out var error))
        {
            MessageBox.Show($"폴더를 만들 수 없습니다:\n{error}", "QuadDir", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        else
        {
            LoadDirectory(_activeTab.CurrentPath, recordHistory: false, pathsToReselect: created is null ? null : [created]);
            FileSystemChangedGlobally?.Invoke();
        }
    }

    public void CreateNewTextFile()
    {
        var name = InputDialog.Show(
            Window.GetWindow(this),
            "새 파일 만들기",
            "새 파일 이름을 입력하세요:",
            "새 텍스트 문서.txt",
            selectWithoutExtension: true);

        if (string.IsNullOrWhiteSpace(name)) return;

        if (!FileOperationsService.CreateEmptyFile(_activeTab.CurrentPath, name, out var created, out var error))
        {
            MessageBox.Show($"파일을 만들 수 없습니다:\n{error}", "QuadDir", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        else
        {
            LoadDirectory(_activeTab.CurrentPath, recordHistory: false, pathsToReselect: created is null ? null : [created]);
            FileSystemChangedGlobally?.Invoke();
        }
    }

    public void CopySelectedPaths()
    {
        var items = GetSelectedItems();
        var text = items.Count > 0
            ? string.Join(Environment.NewLine, items.Select(i => i.FullPath))
            : _activeTab.CurrentPath;

        Clipboard.SetText(text);
        StatusText.Text = "경로가 클립보드에 복사되었습니다.";
    }

    public void ShowSelectedProperties()
    {
        var items = GetSelectedItems();
        var target = items.Count > 0 ? items[0].FullPath : _activeTab.CurrentPath;
        FileOperationsService.ShowProperties(target, Window.GetWindow(this));
    }

    // --- Event Handlers ---

    private void Pane_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        Activated?.Invoke(this);
    }

    private async void Pane_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Don't hijack typing inside AddressTextBox or FilterTextBox
        if (AddressTextBox.IsKeyboardFocusWithin || FilterTextBox.IsKeyboardFocusWithin)
            return;

        var mods = Keyboard.Modifiers;

        if (e.Key == Key.Enter && mods == ModifierKeys.Alt)
        {
            e.Handled = true;
            ShowSelectedProperties();
        }
        else if (e.Key == Key.Enter && mods == ModifierKeys.None)
        {
            e.Handled = true;
            OpenSelectedItem();
        }
        else if (e.Key == Key.Back && mods == ModifierKeys.None)
        {
            e.Handled = true;
            GoUp();
        }
        else if (e.Key == Key.Left && mods == ModifierKeys.Alt)
        {
            e.Handled = true;
            GoBack();
        }
        else if (e.Key == Key.Right && mods == ModifierKeys.Alt)
        {
            e.Handled = true;
            GoForward();
        }
        else if (e.Key == Key.F2)
        {
            e.Handled = true;
            RenameSelected();
        }
        else if (e.Key == Key.F5 && mods == ModifierKeys.None)
        {
            e.Handled = true;
            RefreshCurrentDirectory(preserveSelection: true);
        }
        else if (e.Key == Key.F7 || (e.Key == Key.N && mods == (ModifierKeys.Control | ModifierKeys.Shift)))
        {
            e.Handled = true;
            CreateNewFolder();
        }
        else if (e.Key == Key.Delete || e.Key == Key.F8)
        {
            e.Handled = true;
            await DeleteSelectedAsync(permanent: mods == ModifierKeys.Shift);
        }
        else if (e.Key == Key.C && mods == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            e.Handled = true;
            CopySelectedPaths();
        }
        else if (e.Key == Key.C && mods == ModifierKeys.Control)
        {
            e.Handled = true;
            CopySelected(isCut: false);
        }
        else if (e.Key == Key.X && mods == ModifierKeys.Control)
        {
            e.Handled = true;
            CopySelected(isCut: true);
        }
        else if (e.Key == Key.V && mods == ModifierKeys.Control)
        {
            e.Handled = true;
            await PasteFromClipboardAsync();
        }
        else if (e.Key == Key.A && mods == ModifierKeys.Control)
        {
            e.Handled = true;
            FileListView.SelectedItems.Clear();
            foreach (var item in _displayedItems)
            {
                if (!item.IsParentLink)
                    FileListView.SelectedItems.Add(item);
            }
        }
    }

    private void FileListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateStatusBar();
        SelectedItemChanged?.Invoke(FileListView.SelectedItem as FileSystemItem);
    }

    private void FileItem_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
        {
            OpenSelectedItem();
        }
    }

    private void GridViewColumnHeader_Click(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not GridViewColumnHeader header || header.Tag is not string tag)
            return;

        if (!Enum.TryParse<SortField>(tag, out var field))
            return;

        if (_activeTab.SortField == field)
            _activeTab.SortAscending = !_activeTab.SortAscending;
        else
        {
            _activeTab.SortField = field;
            _activeTab.SortAscending = true;
        }

        ApplyFilterAndSort();
    }

    // --- Drag & Drop ---

    private void FileListView_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStartPoint = e.GetPosition(null);

        // Only initiate drag when clicking directly on an actual file/folder row (not scrollbar/header)
        var hit = e.OriginalSource as DependencyObject;
        if (FindAncestor<ScrollBar>(hit) is not null || FindAncestor<GridViewColumnHeader>(hit) is not null)
        {
            _isDragCandidate = false;
            return;
        }

        var row = FindAncestor<ListViewItem>(hit);
        _isDragCandidate = row?.DataContext is FileSystemItem item && !item.IsParentLink;
    }

    private void FileListView_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDragCandidate || e.LeftButton != MouseButtonState.Pressed)
            return;

        var current = e.GetPosition(null);
        var diff = _dragStartPoint - current;

        if (Math.Abs(diff.X) > SystemParameters.MinimumHorizontalDragDistance ||
            Math.Abs(diff.Y) > SystemParameters.MinimumVerticalDragDistance)
        {
            _isDragCandidate = false;

            var selected = GetSelectedItems();
            if (selected.Count == 0) return;

            var paths = selected.Select(i => i.FullPath).ToArray();
            var data = new DataObject(DataFormats.FileDrop, paths);
            DragDrop.DoDragDrop(FileListView, data, DragDropEffects.Copy | DragDropEffects.Move);
        }
    }

    private void FileListView_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        Activated?.Invoke(this);
        var row = FindAncestor<ListViewItem>(e.OriginalSource as DependencyObject);
        if (row is null)
        {
            FileListView.SelectedItems.Clear();
        }
        else if (!row.IsSelected)
        {
            FileListView.SelectedItems.Clear();
            row.IsSelected = true;
        }
    }

    private void FileListView_DragOver(object sender, DragEventArgs e)
    {
        EvaluateDragOver(e, _activeTab.CurrentPath);
    }

    private async void FileListView_Drop(object sender, DragEventArgs e)
    {
        await HandleDropAsync(e, _activeTab.CurrentPath);
    }

    private void FileItem_DragOver(object sender, DragEventArgs e)
    {
        if (sender is ListViewItem row && row.DataContext is FileSystemItem item && item.IsDirectory)
        {
            EvaluateDragOver(e, item.FullPath);
            if (e.Effects != DragDropEffects.None)
            {
                row.Background = (Brush)FindResource("DropHighlightBrush");
            }
            e.Handled = true;
        }
    }

    private void FileItem_DragLeave(object sender, DragEventArgs e)
    {
        if (sender is ListViewItem row)
        {
            row.ClearValue(BackgroundProperty);
        }
    }

    private async void FileItem_Drop(object sender, DragEventArgs e)
    {
        if (sender is ListViewItem row && row.DataContext is FileSystemItem item && item.IsDirectory)
        {
            row.ClearValue(BackgroundProperty);
            e.Handled = true;
            await HandleDropAsync(e, item.FullPath);
        }
    }

    private static void EvaluateDragOver(DragEventArgs e, string targetDir)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop) || !Directory.Exists(targetDir))
        {
            e.Effects = DragDropEffects.None;
            return;
        }

        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files || files.Length == 0)
        {
            e.Effects = DragDropEffects.None;
            return;
        }

        foreach (var f in files)
        {
            if (Directory.Exists(f) && FileOperationsService.IsSameOrSubPath(f, targetDir))
            {
                e.Effects = DragDropEffects.None;
                return;
            }
        }

        e.Effects = ResolveDropEffect(e.KeyStates, files[0], targetDir);
    }

    private async Task HandleDropAsync(DragEventArgs e, string targetDir)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files || files.Length == 0) return;

        var effect = ResolveDropEffect(e.KeyStates, files[0], targetDir);
        bool isMove = effect == DragDropEffects.Move;

        // Avoid no-op moving a file onto its own current parent directory
        if (isMove && files.All(f => string.Equals(
                Path.GetDirectoryName(f.TrimEnd('\\')),
                targetDir.TrimEnd('\\'),
                StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        var ok = await FileOperationsService.CopyOrMoveAsync(files, targetDir, isMove, Window.GetWindow(this));
        if (ok)
        {
            FileSystemChangedGlobally?.Invoke();
        }
    }

    private static DragDropEffects ResolveDropEffect(DragDropKeyStates keyStates, string sampleSource, string targetDir)
    {
        if (keyStates.HasFlag(DragDropKeyStates.ControlKey))
            return DragDropEffects.Copy;
        if (keyStates.HasFlag(DragDropKeyStates.ShiftKey))
            return DragDropEffects.Move;
        return FileOperationsService.AreSameVolume(sampleSource, targetDir)
            ? DragDropEffects.Move
            : DragDropEffects.Copy;
    }

    // --- Toolbar / Context Menu Clicks ---

    private void Back_Click(object sender, RoutedEventArgs e) => GoBack();
    private void Forward_Click(object sender, RoutedEventArgs e) => GoForward();
    private void Up_Click(object sender, RoutedEventArgs e) => GoUp();
    private void Home_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(_customization.HomePath))
            NavigateTo(_customization.HomePath);
    }
    private void Refresh_Click(object sender, RoutedEventArgs e) => RefreshCurrentDirectory(preserveSelection: true);
    private void AddTab_Click(object sender, RoutedEventArgs e) => AddNewTab();
    private void MaximizePane_Click(object sender, RoutedEventArgs e) => MaximizeRequested?.Invoke(this);
    private void SplitRight_Click(object sender, RoutedEventArgs e) => SplitRequested?.Invoke(this, SplitOrientation.Horizontal);
    private void SplitDown_Click(object sender, RoutedEventArgs e) => SplitRequested?.Invoke(this, SplitOrientation.Vertical);
    private void ClosePane_Click(object sender, RoutedEventArgs e) => ClosePaneRequested?.Invoke(this);
    private void CustomizePane_Click(object sender, RoutedEventArgs e) => OpenCustomizeDialog();
    private void CustomizePane_MouseClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        OpenCustomizeDialog();
    }
    private void AddFavorite_Click(object sender, RoutedEventArgs e) => FavoriteAddRequested?.Invoke(_activeTab.CurrentPath);

    private void ToggleViewMode_Click(object sender, RoutedEventArgs e)
    {
        _activeTab.ViewMode = _activeTab.ViewMode == PaneViewMode.Details ? PaneViewMode.Tiles : PaneViewMode.Details;
        _customization.DefaultViewMode = _activeTab.ViewMode;
        ApplyViewMode(_activeTab.ViewMode);
        CustomizationChanged?.Invoke(this);
    }

    private void ApplyViewMode(PaneViewMode mode)
    {
        if (mode == PaneViewMode.Tiles)
        {
            FileListView.View = null;
            FileListView.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(WrapPanel)));
            FileListView.ItemTemplate = (DataTemplate)FindResource("TileItemTemplate");
            FileListView.ItemContainerStyle = (Style)FindResource("TileItemContainerStyle");
            ScrollViewer.SetHorizontalScrollBarVisibility(FileListView, ScrollBarVisibility.Disabled);
            ViewModeButton.Content = "⊞";
        }
        else
        {
            FileListView.ItemTemplate = null;
            FileListView.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel)));
            FileListView.View = DetailsGridView;
            FileListView.ItemContainerStyle = (Style)FindResource("FileItemContainerStyle");
            ScrollViewer.SetHorizontalScrollBarVisibility(FileListView, ScrollBarVisibility.Auto);
            ViewModeButton.Content = "▤";
        }
    }

    private void AddressTextBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            NavigateTo(AddressTextBox.Text);
            FocusFileList();
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            AddressTextBox.Text = _activeTab.CurrentPath;
            FocusFileList();
        }
    }

    private void AddressTextBox_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        AddressTextBox.SelectAll();
    }

    private void FilterTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressFilterEvent) return;
        _activeTab.FilterText = FilterTextBox.Text;
        UpdateFilterVisuals();
        ApplyFilterAndSort();
        UpdateStatusBar();
    }

    private void FilterTextBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            FilterTextBox.Text = string.Empty;
            FocusFileList();
        }
        else if (e.Key == Key.Enter)
        {
            e.Handled = true;
            FocusFileList();
        }
    }

    private void ClearFilter_Click(object sender, RoutedEventArgs e)
    {
        FilterTextBox.Text = string.Empty;
        FocusFileList();
    }

    private void UpdateFilterVisuals()
    {
        bool empty = string.IsNullOrEmpty(FilterTextBox.Text);
        FilterPlaceholder.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        ClearFilterButton.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
    }

    private void FileContextMenu_Opened(object sender, RoutedEventArgs e)
    {
        var selected = GetSelectedItems();
        bool hasSelection = selected.Count > 0;
        bool singleFolder = selected.Count == 1 && selected[0].IsDirectory;

        CtxOpen.IsEnabled = hasSelection;
        CtxOpenInNewTab.Visibility = singleFolder ? Visibility.Visible : Visibility.Collapsed;
        CtxCut.IsEnabled = hasSelection;
        CtxCopy.IsEnabled = hasSelection;
        CtxPaste.IsEnabled = Clipboard.ContainsFileDropList();
        CtxRename.IsEnabled = selected.Count == 1;
        CtxDelete.IsEnabled = hasSelection;
        CtxPermanentDelete.IsEnabled = hasSelection;
    }

    private void CtxOpen_Click(object sender, RoutedEventArgs e) => OpenSelectedItem();

    private void CtxOpenInNewTab_Click(object sender, RoutedEventArgs e)
    {
        var selected = GetSelectedItems();
        if (selected.Count == 1 && selected[0].IsDirectory)
            AddNewTab(selected[0].FullPath);
    }

    private void CtxCut_Click(object sender, RoutedEventArgs e) => CopySelected(isCut: true);
    private void CtxCopy_Click(object sender, RoutedEventArgs e) => CopySelected(isCut: false);
    private async void CtxPaste_Click(object sender, RoutedEventArgs e) => await PasteFromClipboardAsync();
    private void CtxCopyPath_Click(object sender, RoutedEventArgs e) => CopySelectedPaths();
    private void CtxRename_Click(object sender, RoutedEventArgs e) => RenameSelected();
    private async void CtxDelete_Click(object sender, RoutedEventArgs e) => await DeleteSelectedAsync(permanent: false);
    private async void CtxPermanentDelete_Click(object sender, RoutedEventArgs e) => await DeleteSelectedAsync(permanent: true);
    private void CtxNewFolder_Click(object sender, RoutedEventArgs e) => CreateNewFolder();
    private void CtxNewFile_Click(object sender, RoutedEventArgs e) => CreateNewTextFile();

    private void CtxOpenExplorer_Click(object sender, RoutedEventArgs e)
    {
        var selected = GetSelectedItems();
        FileOperationsService.OpenInExplorer(selected.Count > 0 ? selected[0].FullPath : _activeTab.CurrentPath);
    }

    private void CtxOpenTerminal_Click(object sender, RoutedEventArgs e)
    {
        var selected = GetSelectedItems();
        var dir = selected.Count == 1 && selected[0].IsDirectory ? selected[0].FullPath : _activeTab.CurrentPath;
        FileOperationsService.OpenTerminalHere(dir);
    }

    private void CtxProperties_Click(object sender, RoutedEventArgs e) => ShowSelectedProperties();

    // --- Helpers ---

    private static string NormalizeDirectoryPath(string path)
    {
        var full = Path.GetFullPath(path);
        if (full.Length == 2 && full[1] == ':')
            return full + "\\";
        if (full.Length > 3 && full.EndsWith('\\'))
            return full.TrimEnd('\\');
        return full;
    }

    private static string GetFallbackDirectory()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Directory.Exists(profile) ? profile : @"C:\";
    }

    private static T? FindAncestor<T>(DependencyObject? current) where T : DependencyObject
    {
        while (current is not null)
        {
            if (current is T match) return match;
            current = VisualTreeHelper.GetParent(current);
        }
        return null;
    }
}
