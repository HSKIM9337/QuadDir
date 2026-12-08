using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;

namespace QuadDir.Models;

public sealed class PaneTabState : INotifyPropertyChanged
{
    private string _currentPath = string.Empty;
    private string _filterText = string.Empty;
    private bool _isActive;
    private SortField _sortField = SortField.Name;
    private bool _sortAscending = true;
    private PaneViewMode _viewMode = PaneViewMode.Details;

    public Stack<string> BackHistory { get; } = new();
    public Stack<string> ForwardHistory { get; } = new();

    public string CurrentPath
    {
        get => _currentPath;
        set
        {
            if (_currentPath != value)
            {
                _currentPath = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(Title));
            }
        }
    }

    public string Title
    {
        get
        {
            if (string.IsNullOrWhiteSpace(_currentPath)) return "내 PC";
            var trimmed = _currentPath.TrimEnd('\\');
            if (trimmed.Length <= 2 && trimmed.EndsWith(':'))
                return trimmed + "\\";
            var name = Path.GetFileName(trimmed);
            return string.IsNullOrEmpty(name) ? _currentPath : name;
        }
    }

    public string FilterText
    {
        get => _filterText;
        set
        {
            if (_filterText != value)
            {
                _filterText = value;
                OnPropertyChanged();
            }
        }
    }

    public bool IsActive
    {
        get => _isActive;
        set
        {
            if (_isActive != value)
            {
                _isActive = value;
                OnPropertyChanged();
            }
        }
    }

    public SortField SortField
    {
        get => _sortField;
        set
        {
            if (_sortField != value)
            {
                _sortField = value;
                OnPropertyChanged();
            }
        }
    }

    public bool SortAscending
    {
        get => _sortAscending;
        set
        {
            if (_sortAscending != value)
            {
                _sortAscending = value;
                OnPropertyChanged();
            }
        }
    }

    public PaneViewMode ViewMode
    {
        get => _viewMode;
        set
        {
            if (_viewMode != value)
            {
                _viewMode = value;
                OnPropertyChanged();
            }
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
