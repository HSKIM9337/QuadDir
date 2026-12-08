using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using QuadDir.Controls;
using QuadDir.Dialogs;
using QuadDir.Models;

namespace QuadDir;

public partial class MainWindow : Window
{
    private readonly Dictionary<string, ExplorerPane> _paneMap = new(StringComparer.Ordinal);
    private LayoutNode _rootLayout = null!;
    private ExplorerPane _activePane = null!;
    private ExplorerPane? _maximizedPane;

    public MainWindow()
    {
        InitializeComponent();

        var settings = App.SettingsService.Current;
        Width = Math.Max(MinWidth, settings.WindowWidth);
        Height = Math.Max(MinHeight, settings.WindowHeight);
        if (settings.WindowMaximized)
            WindowState = WindowState.Maximized;

        // Instantiate all saved panes
        for (int i = 0; i < settings.Panes.Count; i++)
        {
            var saved = settings.Panes[i];
            var pane = CreatePaneInstance(i, saved);
            _paneMap[pane.PaneId] = pane;
        }

        _rootLayout = settings.LayoutTree?.Clone()
            ?? SnapLayoutPresets.FromLegacyLayoutMode(settings.Layout, _paneMap.Keys.ToList());

        // Ensure every leaf referenced in _rootLayout exists in _paneMap
        var leafIds = _rootLayout.GetLeafPaneIds();
        foreach (var id in leafIds)
        {
            if (!_paneMap.ContainsKey(id))
            {
                var fallback = new PaneSavedState { Id = id, Tabs = [GetDefaultFolder()] };
                _paneMap[id] = CreatePaneInstance(_paneMap.Count, fallback);
            }
        }

        _activePane = _paneMap[leafIds[0]];
        _activePane.SetActivePane(true);

        FolderTree.FolderSelected += path => _activePane.NavigateTo(path);

        SyncToolbarToggles();
        ApplySidePanelsVisibility();
        RenderLayout();

        Loaded += (_, _) => _activePane.FocusFileList();
    }

    private ExplorerPane CreatePaneInstance(int displayIndex, PaneSavedState savedState)
    {
        var pane = new ExplorerPane();
        pane.Activated += OnPaneActivated;
        pane.MaximizeRequested += OnPaneMaximizeRequested;
        pane.SplitRequested += OnPaneSplitRequested;
        pane.ClosePaneRequested += OnPaneCloseRequested;
        pane.SelectedItemChanged += OnPaneSelectedItemChanged;
        pane.FavoriteAddRequested += OnAddFavorite;
        pane.FileSystemChangedGlobally += RefreshAllPanes;
        pane.CustomizationChanged += _ => SaveWorkspaceState();
        pane.ApplyStyleToAllRequested += style =>
        {
            foreach (var p in GetVisiblePanes())
                p.ApplyCopiedStyle(style);
            SaveWorkspaceState();
        };
        pane.Initialize(displayIndex, savedState);
        return pane;
    }

    private List<ExplorerPane> GetVisiblePanes()
    {
        var ids = _rootLayout.GetLeafPaneIds();
        var list = new List<ExplorerPane>(ids.Count);
        foreach (var id in ids)
        {
            if (_paneMap.TryGetValue(id, out var pane))
                list.Add(pane);
        }
        return list;
    }

    private void SyncToolbarToggles()
    {
        var s = App.SettingsService.Current;
        TreeToggle.IsChecked = s.ShowFolderTree;
        PreviewToggle.IsChecked = s.ShowPreviewPane;
        HiddenToggle.IsChecked = s.ShowHiddenFiles;
        ColorToggle.IsChecked = s.EnableColorCoding;
        var currentTheme = ThemeCatalog.Resolve(s.ThemeName, s.IsDarkTheme);
        ThemeButton.Content = $"테마: {currentTheme.DisplayName.Split(' ')[0]} ▾";
    }

    private void ApplySidePanelsVisibility()
    {
        var s = App.SettingsService.Current;

        if (s.ShowFolderTree)
        {
            TreeColumn.Width = new GridLength(225);
            TreeSplitterColumn.Width = new GridLength(5);
            FolderTree.Visibility = Visibility.Visible;
            TreeSplitter.Visibility = Visibility.Visible;
        }
        else
        {
            TreeColumn.Width = new GridLength(0);
            TreeSplitterColumn.Width = new GridLength(0);
            FolderTree.Visibility = Visibility.Collapsed;
            TreeSplitter.Visibility = Visibility.Collapsed;
        }

        if (s.ShowPreviewPane)
        {
            PreviewColumn.Width = new GridLength(300);
            PreviewSplitterColumn.Width = new GridLength(5);
            PreviewPane.Visibility = Visibility.Visible;
            PreviewSplitter.Visibility = Visibility.Visible;
            PreviewPane.ShowItem(_activePane.GetSelectedItems().FirstOrDefault());
        }
        else
        {
            PreviewColumn.Width = new GridLength(0);
            PreviewSplitterColumn.Width = new GridLength(0);
            PreviewPane.Visibility = Visibility.Collapsed;
            PreviewSplitter.Visibility = Visibility.Collapsed;
        }
    }

    // --- Recursive Dynamic N-Pane Layout Engine ---

    private void RenderLayout()
    {
        DetachAllPanesFromVisualTree();
        PaneHostGrid.Children.Clear();
        PaneHostGrid.RowDefinitions.Clear();
        PaneHostGrid.ColumnDefinitions.Clear();

        var visiblePanes = GetVisiblePanes();
        bool canClose = visiblePanes.Count > 1;
        for (int i = 0; i < visiblePanes.Count; i++)
        {
            visiblePanes[i].UpdatePaneNumber(i, canClose);
            visiblePanes[i].SetMaximizedState(false);
        }

        if (_maximizedPane is not null && visiblePanes.Contains(_maximizedPane))
        {
            _maximizedPane.SetMaximizedState(true);
            PaneHostGrid.Children.Add(_maximizedPane);
        }
        else
        {
            _maximizedPane = null;
            var rootVisual = BuildVisualNode(_rootLayout);
            PaneHostGrid.Children.Add(rootVisual);
        }

        UpdateGlobalFooter();
    }

    private UIElement BuildVisualNode(LayoutNode node)
    {
        if (node.IsLeaf && node.PaneId is not null && _paneMap.TryGetValue(node.PaneId, out var pane))
        {
            return pane;
        }

        var firstNode = node.First ?? LayoutNode.Leaf(_activePane.PaneId);
        var secondNode = node.Second ?? LayoutNode.Leaf(_activePane.PaneId);

        double ratio = Math.Clamp(node.Ratio, 0.12, 0.88);
        var grid = new Grid();

        if (node.Orientation == SplitOrientation.Horizontal)
        {
            var col0 = new ColumnDefinition { Width = new GridLength(ratio, GridUnitType.Star), MinWidth = 150 };
            var colSep = new ColumnDefinition { Width = new GridLength(5) };
            var col1 = new ColumnDefinition { Width = new GridLength(1.0 - ratio, GridUnitType.Star), MinWidth = 150 };
            grid.ColumnDefinitions.Add(col0);
            grid.ColumnDefinitions.Add(colSep);
            grid.ColumnDefinitions.Add(col1);

            var firstEl = BuildVisualNode(firstNode);
            var secondEl = BuildVisualNode(secondNode);

            Grid.SetColumn(firstEl, 0);
            Grid.SetColumn(secondEl, 2);

            var splitter = new GridSplitter
            {
                Width = 5,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                ResizeDirection = GridResizeDirection.Columns
            };
            Grid.SetColumn(splitter, 1);

            splitter.DragCompleted += (_, _) =>
            {
                double total = col0.ActualWidth + col1.ActualWidth;
                if (total > 10)
                {
                    node.Ratio = Math.Clamp(col0.ActualWidth / total, 0.12, 0.88);
                    SaveWorkspaceState();
                }
            };

            grid.Children.Add(firstEl);
            grid.Children.Add(splitter);
            grid.Children.Add(secondEl);
        }
        else
        {
            var row0 = new RowDefinition { Height = new GridLength(ratio, GridUnitType.Star), MinHeight = 110 };
            var rowSep = new RowDefinition { Height = new GridLength(5) };
            var row1 = new RowDefinition { Height = new GridLength(1.0 - ratio, GridUnitType.Star), MinHeight = 110 };
            grid.RowDefinitions.Add(row0);
            grid.RowDefinitions.Add(rowSep);
            grid.RowDefinitions.Add(row1);

            var firstEl = BuildVisualNode(firstNode);
            var secondEl = BuildVisualNode(secondNode);

            Grid.SetRow(firstEl, 0);
            Grid.SetRow(secondEl, 2);

            var splitter = new GridSplitter
            {
                Height = 5,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                ResizeDirection = GridResizeDirection.Rows
            };
            Grid.SetRow(splitter, 1);

            splitter.DragCompleted += (_, _) =>
            {
                double total = row0.ActualHeight + row1.ActualHeight;
                if (total > 10)
                {
                    node.Ratio = Math.Clamp(row0.ActualHeight / total, 0.12, 0.88);
                    SaveWorkspaceState();
                }
            };

            grid.Children.Add(firstEl);
            grid.Children.Add(splitter);
            grid.Children.Add(secondEl);
        }

        return grid;
    }

    private void DetachAllPanesFromVisualTree()
    {
        foreach (var pane in _paneMap.Values)
        {
            if (pane.Parent is Panel parentPanel)
            {
                parentPanel.Children.Remove(pane);
            }
        }
    }

    // --- Split, Close & Snap Layout Operations ---

    private void SplitPane(ExplorerPane sourcePane, SplitOrientation orientation)
    {
        _maximizedPane = null;

        var newId = "pane-" + Guid.NewGuid().ToString("N")[..8];
        var initialPath = Directory.Exists(sourcePane.CurrentPath) ? sourcePane.CurrentPath : GetDefaultFolder();
        var newState = new PaneSavedState
        {
            Id = newId,
            Tabs = [initialPath],
            ActiveTabIndex = 0
        };

        var newPane = CreatePaneInstance(_paneMap.Count, newState);
        _paneMap[newId] = newPane;

        _rootLayout = LayoutNode.SplitLeaf(_rootLayout, sourcePane.PaneId, newId, orientation, 0.5);
        RenderLayout();
        OnPaneActivated(newPane);
        newPane.FocusFileList();
        SaveWorkspaceState();
    }

    private void ClosePane(ExplorerPane pane)
    {
        var visible = GetVisiblePanes();
        if (visible.Count <= 1) return;

        _maximizedPane = null;
        var updated = LayoutNode.RemoveLeaf(_rootLayout, pane.PaneId);
        if (updated is null) return;

        _rootLayout = updated;
        pane.Cleanup();
        _paneMap.Remove(pane.PaneId);

        var remaining = GetVisiblePanes();
        if (ReferenceEquals(_activePane, pane) && remaining.Count > 0)
        {
            _activePane = remaining[0];
            _activePane.SetActivePane(true);
        }

        RenderLayout();
        _activePane.FocusFileList();
        SaveWorkspaceState();
    }

    private void ApplySnapPreset(SnapLayoutPreset preset)
    {
        _maximizedPane = null;

        // Reuse existing panes in visual order (plus any parked panes in _paneMap) so tabs & colors are preserved!
        var orderedIds = _rootLayout.GetLeafPaneIds();
        foreach (var extraId in _paneMap.Keys)
        {
            if (!orderedIds.Contains(extraId))
                orderedIds.Add(extraId);
        }

        while (orderedIds.Count < preset.PaneCount)
        {
            var newId = "pane-" + Guid.NewGuid().ToString("N")[..8];
            var newState = new PaneSavedState
            {
                Id = newId,
                Tabs = [Directory.Exists(_activePane.CurrentPath) ? _activePane.CurrentPath : GetDefaultFolder()],
                ActiveTabIndex = 0
            };
            _paneMap[newId] = CreatePaneInstance(orderedIds.Count, newState);
            orderedIds.Add(newId);
        }

        _rootLayout = preset.BuildTree(orderedIds);

        var newVisible = GetVisiblePanes();
        if (!newVisible.Contains(_activePane) && newVisible.Count > 0)
        {
            _activePane.SetActivePane(false);
            _activePane = newVisible[0];
            _activePane.SetActivePane(true);
        }

        RenderLayout();
        SaveWorkspaceState();
        GlobalStatusText.Text = $"배열 적용됨: {preset.Name}  (경계선 드래그로 각 창 크기를 자유롭게 조절할 수 있습니다)";
    }

    // --- Windows 11 Style Snap Layout Popup Builder ---

    private void SnapLayoutButton_Click(object sender, RoutedEventArgs e)
    {
        BuildSnapPopupContent();
        SnapLayoutPopup.IsOpen = !SnapLayoutPopup.IsOpen;
    }

    private void BuildSnapPopupContent()
    {
        SnapPresetsContainer.Children.Clear();

        foreach (var group in SnapLayoutPresets.All.GroupBy(p => p.Category))
        {
            SnapPresetsContainer.Children.Add(new TextBlock
            {
                Text = group.Key,
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)FindResource("TextSecondaryBrush"),
                Margin = new Thickness(0, 6, 0, 4)
            });

            var wrap = new WrapPanel();
            foreach (var preset in group)
            {
                wrap.Children.Add(CreateSnapPresetTile(preset));
            }
            SnapPresetsContainer.Children.Add(wrap);
        }
    }

    private Button CreateSnapPresetTile(SnapLayoutPreset preset)
    {
        var sampleIds = Enumerable.Range(1, preset.PaneCount).Select(i => i.ToString()).ToList();
        var sampleTree = preset.BuildTree(sampleIds);

        var preview = BuildThumbnailVisual(sampleTree);
        preview.Width = 76;
        preview.Height = 46;

        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        stack.Children.Add(preview);
        stack.Children.Add(new TextBlock
        {
            Text = preset.Name,
            FontSize = 10.5,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 4, 0, 0),
            Foreground = (Brush)FindResource("TextPrimaryBrush")
        });

        var btn = new Button
        {
            Content = stack,
            Style = (Style)FindResource("ToolbarButtonStyle"),
            Width = 116,
            Padding = new Thickness(6, 6, 6, 5),
            Margin = new Thickness(0, 0, 6, 6),
            ToolTip = $"{preset.Name} 배열로 전환"
        };

        btn.Click += (_, _) =>
        {
            SnapLayoutPopup.IsOpen = false;
            ApplySnapPreset(preset);
        };

        return btn;
    }

    private FrameworkElement BuildThumbnailVisual(LayoutNode node)
    {
        if (node.IsLeaf)
        {
            return new Border
            {
                Background = (Brush)FindResource("AccentSoftBrush"),
                BorderBrush = (Brush)FindResource("AccentBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(2),
                Margin = new Thickness(1.2),
                Child = new TextBlock
                {
                    Text = node.PaneId,
                    FontSize = 8.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = (Brush)FindResource("AccentBrush"),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
        }

        var g = new Grid();
        if (node.Orientation == SplitOrientation.Horizontal)
        {
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(node.Ratio, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0 - node.Ratio, GridUnitType.Star) });
            var c1 = BuildThumbnailVisual(node.First!);
            var c2 = BuildThumbnailVisual(node.Second!);
            Grid.SetColumn(c1, 0);
            Grid.SetColumn(c2, 1);
            g.Children.Add(c1);
            g.Children.Add(c2);
        }
        else
        {
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(node.Ratio, GridUnitType.Star) });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1.0 - node.Ratio, GridUnitType.Star) });
            var c1 = BuildThumbnailVisual(node.First!);
            var c2 = BuildThumbnailVisual(node.Second!);
            Grid.SetRow(c1, 0);
            Grid.SetRow(c2, 1);
            g.Children.Add(c1);
            g.Children.Add(c2);
        }
        return g;
    }

    // --- Pane Callbacks ---

    private void OnPaneActivated(ExplorerPane pane)
    {
        if (ReferenceEquals(_activePane, pane)) return;
        _activePane.SetActivePane(false);
        _activePane = pane;
        _activePane.SetActivePane(true);
        UpdateGlobalFooter();

        if (App.SettingsService.Current.ShowPreviewPane)
        {
            PreviewPane.ShowItem(_activePane.GetSelectedItems().FirstOrDefault());
        }
    }

    private void OnPaneMaximizeRequested(ExplorerPane pane)
    {
        if (_maximizedPane is not null && ReferenceEquals(_maximizedPane, pane))
        {
            _maximizedPane = null;
        }
        else
        {
            _maximizedPane = pane;
            OnPaneActivated(pane);
        }
        RenderLayout();
    }

    private void OnPaneSplitRequested(ExplorerPane pane, SplitOrientation orientation)
    {
        SplitPane(pane, orientation);
    }

    private void OnPaneCloseRequested(ExplorerPane pane)
    {
        ClosePane(pane);
    }

    private void OnPaneSelectedItemChanged(FileSystemItem? item)
    {
        if (App.SettingsService.Current.ShowPreviewPane)
        {
            PreviewPane.ShowItem(item);
        }
    }

    private void OnAddFavorite(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return;

        var defaultName = Path.GetFileName(path.TrimEnd('\\'));
        if (string.IsNullOrWhiteSpace(defaultName)) defaultName = path;

        var name = InputDialog.Show(this, "즐겨찾기 추가", $"즐겨찾기 이름을 입력하세요:\n{path}", defaultName);
        if (string.IsNullOrWhiteSpace(name)) return;

        App.SettingsService.Current.Favorites.Add(new FavoriteItem { Name = name, Path = path });
        App.SettingsService.Save();
        GlobalStatusText.Text = $"즐겨찾기 추가됨: {name} ({path})";
    }

    private void RefreshAllPanes()
    {
        foreach (var p in GetVisiblePanes())
            p.RefreshCurrentDirectory(preserveSelection: true);
    }

    private void SaveWorkspaceState()
    {
        var s = App.SettingsService.Current;
        s.LayoutTree = _rootLayout.Clone();
        s.Panes = CaptureOrderedPaneStates();
        App.SettingsService.Save();
    }

    private List<PaneSavedState> CaptureOrderedPaneStates()
    {
        var states = new List<PaneSavedState>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var id in _rootLayout.GetLeafPaneIds())
        {
            if (_paneMap.TryGetValue(id, out var pane) && seen.Add(id))
                states.Add(pane.CaptureState());
        }

        // Also preserve parked panes so switching back from 2-pane to 4-pane keeps their tabs & colors
        foreach (var kv in _paneMap)
        {
            if (seen.Add(kv.Key))
                states.Add(kv.Value.CaptureState());
        }

        return states;
    }

    private void UpdateGlobalFooter()
    {
        int total = _rootLayout.GetLeafPaneIds().Count;
        var label = string.IsNullOrWhiteSpace(_activePane.Customization.Label)
            ? $"{_activePane.PaneIndex + 1}번"
            : $"{_activePane.PaneIndex + 1}번({_activePane.Customization.Label})";
        GlobalStatusText.Text = $"열린 패널 {total}개  |  활성: {label} ({_activePane.CurrentPath})  |  Ctrl+1~9 전환 · ◫/⬓ 자유 분할 · 경계선 드래그로 크기 조절";
    }

    // --- Toolbar Events ---

    private void ToolbarSplitRight_Click(object sender, RoutedEventArgs e) => SplitPane(_activePane, SplitOrientation.Horizontal);
    private void ToolbarSplitDown_Click(object sender, RoutedEventArgs e) => SplitPane(_activePane, SplitOrientation.Vertical);

    private void PopupSplitRight_Click(object sender, RoutedEventArgs e)
    {
        SnapLayoutPopup.IsOpen = false;
        SplitPane(_activePane, SplitOrientation.Horizontal);
    }

    private void PopupSplitDown_Click(object sender, RoutedEventArgs e)
    {
        SnapLayoutPopup.IsOpen = false;
        SplitPane(_activePane, SplitOrientation.Vertical);
    }

    private void FavoritesButton_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        var favorites = App.SettingsService.Current.Favorites;

        if (favorites.Count == 0)
        {
            menu.Items.Add(new MenuItem { Header = "(저장된 즐겨찾기 없음)", IsEnabled = false });
        }
        else
        {
            foreach (var fav in favorites.ToList())
            {
                var item = new MenuItem { Header = $"{fav.Name}   ({fav.Path})" };
                item.Click += (_, _) => _activePane.NavigateTo(fav.Path);
                menu.Items.Add(item);
            }
        }

        menu.Items.Add(new Separator());

        var addItem = new MenuItem { Header = "+ 현재 활성 폴더 즐겨찾기에 추가 (Ctrl+D)" };
        addItem.Click += (_, _) => OnAddFavorite(_activePane.CurrentPath);
        menu.Items.Add(addItem);

        if (favorites.Count > 0)
        {
            var removeMenu = new MenuItem { Header = "즐겨찾기 삭제" };
            foreach (var fav in favorites.ToList())
            {
                var delItem = new MenuItem { Header = $"× {fav.Name}" };
                delItem.Click += (_, _) =>
                {
                    favorites.Remove(fav);
                    App.SettingsService.Save();
                };
                removeMenu.Items.Add(delItem);
            }
            menu.Items.Add(removeMenu);
        }

        menu.PlacementTarget = FavoritesButton;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private void WorkspacesButton_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        var workspaces = App.SettingsService.Current.Workspaces;

        if (workspaces.Count == 0)
        {
            menu.Items.Add(new MenuItem { Header = "(저장된 작업공간 없음)", IsEnabled = false });
        }
        else
        {
            foreach (var ws in workspaces.ToList())
            {
                int count = ws.LayoutTree?.GetLeafPaneIds().Count ?? ws.Panes.Count;
                var item = new MenuItem { Header = $"{ws.Name}  ({count}개 패널)" };
                item.Click += (_, _) => RestoreWorkspace(ws);
                menu.Items.Add(item);
            }
        }

        menu.Items.Add(new Separator());

        var saveItem = new MenuItem { Header = "+ 현재 배열 · 크기 · 패널 색상 전체 저장..." };
        saveItem.Click += (_, _) => SaveCurrentWorkspace();
        menu.Items.Add(saveItem);

        if (workspaces.Count > 0)
        {
            var deleteMenu = new MenuItem { Header = "작업공간 삭제" };
            foreach (var ws in workspaces.ToList())
            {
                var delItem = new MenuItem { Header = $"× {ws.Name}" };
                delItem.Click += (_, _) =>
                {
                    workspaces.Remove(ws);
                    App.SettingsService.Save();
                };
                deleteMenu.Items.Add(delItem);
            }
            menu.Items.Add(deleteMenu);
        }

        menu.PlacementTarget = WorkspacesButton;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private void SaveCurrentWorkspace()
    {
        var name = InputDialog.Show(this, "작업공간 저장", "현재 배열, 분할 크기 비율, 모든 패널의 탭과 색상을 저장할 이름을 입력하세요:", "업무 기본");
        if (string.IsNullOrWhiteSpace(name)) return;

        var preset = new WorkspacePreset
        {
            Name = name,
            LayoutTree = _rootLayout.Clone(),
            Panes = CaptureOrderedPaneStates()
        };

        var list = App.SettingsService.Current.Workspaces;
        list.RemoveAll(w => string.Equals(w.Name, name, StringComparison.OrdinalIgnoreCase));
        list.Add(preset);
        App.SettingsService.Save();

        GlobalStatusText.Text = $"작업공간 '{name}' 저장 완료";
    }

    private void RestoreWorkspace(WorkspacePreset preset)
    {
        _maximizedPane = null;

        foreach (var old in _paneMap.Values)
            old.Cleanup();
        _paneMap.Clear();

        for (int i = 0; i < preset.Panes.Count; i++)
        {
            var saved = preset.Panes[i];
            if (string.IsNullOrWhiteSpace(saved.Id))
                saved.Id = $"pane-{i + 1}";
            var pane = CreatePaneInstance(i, saved);
            _paneMap[pane.PaneId] = pane;
        }

        _rootLayout = preset.LayoutTree?.Clone()
            ?? SnapLayoutPresets.FromLegacyLayoutMode(preset.Layout, _paneMap.Keys.ToList());

        var visible = GetVisiblePanes();
        if (visible.Count > 0)
        {
            _activePane = visible[0];
            _activePane.SetActivePane(true);
        }

        RenderLayout();
        SaveWorkspaceState();
        GlobalStatusText.Text = $"작업공간 '{preset.Name}' 불러오기 완료";
    }

    private void TreeToggle_Click(object sender, RoutedEventArgs e)
    {
        App.SettingsService.Current.ShowFolderTree = TreeToggle.IsChecked == true;
        ApplySidePanelsVisibility();
        App.SettingsService.Save();
    }

    private void PreviewToggle_Click(object sender, RoutedEventArgs e)
    {
        App.SettingsService.Current.ShowPreviewPane = PreviewToggle.IsChecked == true;
        ApplySidePanelsVisibility();
        App.SettingsService.Save();
    }

    private void HiddenToggle_Click(object sender, RoutedEventArgs e)
    {
        App.SettingsService.Current.ShowHiddenFiles = HiddenToggle.IsChecked == true;
        App.SettingsService.Save();
        RefreshAllPanes();
        if (App.SettingsService.Current.ShowFolderTree)
            FolderTree.LoadTree();
    }

    private void ColorToggle_Click(object sender, RoutedEventArgs e)
    {
        App.SettingsService.Current.EnableColorCoding = ColorToggle.IsChecked == true;
        App.SettingsService.Save();
        RefreshAllPanes();
    }

    private void ThemeButton_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        var active = ThemeCatalog.Resolve(App.SettingsService.Current.ThemeName, App.SettingsService.Current.IsDarkTheme);

        foreach (var theme in ThemeCatalog.All)
        {
            var swatch = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            swatch.Children.Add(new Border
            {
                Width = 10,
                Height = 14,
                CornerRadius = new CornerRadius(2, 0, 0, 2),
                Background = PaneCustomizeDialog.TryParseBrush(theme.PrimaryPreviewHex) ?? Brushes.Gray,
                BorderBrush = (Brush)FindResource("InputBorderBrush"),
                BorderThickness = new Thickness(1, 1, 0, 1)
            });
            swatch.Children.Add(new Border
            {
                Width = 10,
                Height = 14,
                CornerRadius = new CornerRadius(0, 2, 2, 0),
                Background = PaneCustomizeDialog.TryParseBrush(theme.AccentPreviewHex) ?? Brushes.Blue,
                BorderBrush = (Brush)FindResource("InputBorderBrush"),
                BorderThickness = new Thickness(0, 1, 1, 1),
                Margin = new Thickness(0, 0, 6, 0)
            });

            var item = new MenuItem
            {
                Header = theme.DisplayName,
                Icon = swatch,
                IsCheckable = true,
                IsChecked = string.Equals(theme.Key, active.Key, StringComparison.OrdinalIgnoreCase)
            };
            item.Click += (_, _) =>
            {
                App.ApplyTheme(theme.Key);
                App.SettingsService.Save();
                SyncToolbarToggles();
                foreach (var p in _paneMap.Values)
                    p.ApplySettingsVisuals();
                GlobalStatusText.Text = $"테마 적용됨: {theme.DisplayName}";
            };
            menu.Items.Add(item);
        }

        menu.PlacementTarget = ThemeButton;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SettingsDialog { Owner = this };
        if (dlg.ShowDialog() == true)
        {
            SyncToolbarToggles();
            ApplySidePanelsVisibility();
            foreach (var p in _paneMap.Values)
                p.ApplySettingsVisuals();
        }
    }

    private void QuickNewFolder_Click(object sender, RoutedEventArgs e) => _activePane.CreateNewFolder();
    private void QuickCopy_Click(object sender, RoutedEventArgs e) => _activePane.CopySelected(isCut: false);
    private void QuickCut_Click(object sender, RoutedEventArgs e) => _activePane.CopySelected(isCut: true);
    private async void QuickPaste_Click(object sender, RoutedEventArgs e) => await _activePane.PasteFromClipboardAsync();
    private void QuickRename_Click(object sender, RoutedEventArgs e) => _activePane.RenameSelected();
    private async void QuickDelete_Click(object sender, RoutedEventArgs e) => await _activePane.DeleteSelectedAsync(permanent: false);
    private void RefreshAll_Click(object sender, RoutedEventArgs e) => RefreshAllPanes();

    // --- Global Keyboard Shortcuts ---

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var mods = Keyboard.Modifiers;

        if (mods == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.D1: FocusPaneByIndex(0); e.Handled = true; break;
                case Key.D2: FocusPaneByIndex(1); e.Handled = true; break;
                case Key.D3: FocusPaneByIndex(2); e.Handled = true; break;
                case Key.D4: FocusPaneByIndex(3); e.Handled = true; break;
                case Key.D5: FocusPaneByIndex(4); e.Handled = true; break;
                case Key.D6: FocusPaneByIndex(5); e.Handled = true; break;
                case Key.D7: FocusPaneByIndex(6); e.Handled = true; break;
                case Key.D8: FocusPaneByIndex(7); e.Handled = true; break;
                case Key.D9: FocusPaneByIndex(8); e.Handled = true; break;
                case Key.T: _activePane.AddNewTab(); e.Handled = true; break;
                case Key.W: _activePane.CloseActiveTab(); e.Handled = true; break;
                case Key.Tab: _activePane.CycleTab(forward: true); e.Handled = true; break;
                case Key.L: _activePane.FocusAddressBar(); e.Handled = true; break;
                case Key.F: _activePane.FocusFilterBox(); e.Handled = true; break;
                case Key.D: OnAddFavorite(_activePane.CurrentPath); e.Handled = true; break;
                case Key.E:
                    TreeToggle.IsChecked = !(TreeToggle.IsChecked == true);
                    TreeToggle_Click(this, new RoutedEventArgs());
                    e.Handled = true;
                    break;
                case Key.H:
                    HiddenToggle.IsChecked = !(HiddenToggle.IsChecked == true);
                    HiddenToggle_Click(this, new RoutedEventArgs());
                    e.Handled = true;
                    break;
                case Key.F5:
                    RefreshAllPanes(); e.Handled = true; break;
            }
        }
        else if (mods == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            if (e.Key == Key.Tab)
            {
                _activePane.CycleTab(forward: false);
                e.Handled = true;
            }
            else if (e.Key == Key.W)
            {
                ClosePane(_activePane);
                e.Handled = true;
            }
        }
        else if (mods == (ModifierKeys.Control | ModifierKeys.Alt))
        {
            if (e.Key == Key.Right || e.SystemKey == Key.Right)
            {
                SplitPane(_activePane, SplitOrientation.Horizontal);
                e.Handled = true;
            }
            else if (e.Key == Key.Down || e.SystemKey == Key.Down)
            {
                SplitPane(_activePane, SplitOrientation.Vertical);
                e.Handled = true;
            }
        }
        else if (mods == ModifierKeys.Alt && e.SystemKey == Key.P)
        {
            PreviewToggle.IsChecked = !(PreviewToggle.IsChecked == true);
            PreviewToggle_Click(this, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (mods == ModifierKeys.Alt && e.SystemKey == Key.D)
        {
            _activePane.FocusAddressBar();
            e.Handled = true;
        }
    }

    private void FocusPaneByIndex(int index)
    {
        var visible = GetVisiblePanes();
        if (index < 0 || index >= visible.Count) return;
        var pane = visible[index];
        OnPaneActivated(pane);
        pane.FocusFileList();
    }

    private static string GetDefaultFolder()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Directory.Exists(profile) ? profile : @"C:\";
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        var s = App.SettingsService.Current;
        s.WindowMaximized = WindowState == WindowState.Maximized;
        if (WindowState == WindowState.Normal)
        {
            s.WindowWidth = Width;
            s.WindowHeight = Height;
        }

        s.LayoutTree = _rootLayout.Clone();
        s.Panes = CaptureOrderedPaneStates();
        App.SettingsService.Save();

        foreach (var p in _paneMap.Values)
            p.Cleanup();
    }
}
