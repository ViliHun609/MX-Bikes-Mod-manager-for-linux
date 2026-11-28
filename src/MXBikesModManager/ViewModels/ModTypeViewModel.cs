using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MXBikesModManager.Models;
using MXBikesModManager.Services;

namespace MXBikesModManager.ViewModels;

public sealed partial class CategoryFilterViewModel : ObservableObject
{
    public CategoryFilterViewModel(string name, bool isAll = false)
    {
        Name = name;
        IsAll = isAll;
    }

    public string Name { get; }
    public bool IsAll { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CountText))]
    private int _count;

    public string DisplayName => IsAll ? "All" : Name;
    public string CountText => Count.ToString();
}

public sealed partial class ModTypeViewModel : ObservableObject
{
    public const string FilterAll = "All mods";
    public const string FilterEnabled = "Enabled only";
    public const string FilterDisabled = "Disabled only";

    private readonly Func<ModItemViewModel, bool, bool> _toggleHandler;

    public ModTypeViewModel(
        ModTypeConfig type,
        Func<ModItemViewModel, bool, bool> toggleHandler,
        Action<string> openInFileManager,
        Action<string> copyPath)
    {
        Type = type;
        _toggleHandler = toggleHandler;
        Categories.Add(new CategoryFilterViewModel("All", isAll: true));
        _selectedCategory = Categories[0];
        _openInFileManager = openInFileManager;
        _copyPath = copyPath;
    }

    private readonly Action<string> _openInFileManager;
    private readonly Action<string> _copyPath;

    public MainWindowViewModel? Owner { get; set; }

    public ModTypeConfig Type { get; }
    public ObservableCollection<ModItemViewModel> AllItems { get; } = new();
    public ObservableCollection<ModItemViewModel> FilteredItems { get; } = new();
    public ObservableCollection<CategoryFilterViewModel> Categories { get; } = new();

    public string Title => Type.DisplayTitle;
    public Geometry IconGeometry => AppIcons.Resolve(Type.Icon);
    public bool HasCategories => Categories.Count > 1;

    public bool IsBikes =>
        string.Equals(Type.Key, "bikes", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(Type.Folder, "bikes", StringComparison.OrdinalIgnoreCase);

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private bool _hideDisabled;

    /// <summary>All mods, enabled only, or disabled only.</summary>
    [ObservableProperty]
    private string _enabledFilter = FilterAll;

    [ObservableProperty]
    private bool _smoothScrolling = true;

    /// <summary>True when the toolbar is too narrow for the full bulk-action row.</summary>
    [ObservableProperty]
    private bool _isCompact;

    [ObservableProperty]
    private CategoryFilterViewModel? _selectedCategory;

    [ObservableProperty]
    private string _sortMode = "Name";

    public int TotalCount => AllItems.Count;

    public IReadOnlyList<string> SortModes { get; } = new[] { "Name", "Name (Z-A)", "Category", "Largest", "Newest" };

    public IReadOnlyList<string> EnabledFilters { get; } = new[] { FilterAll, FilterEnabled, FilterDisabled };

    [RelayCommand]
    private void SetSortMode(string? mode)
    {
        if (!string.IsNullOrWhiteSpace(mode)) SortMode = mode!;
    }

    [RelayCommand]
    private void SetEnabledFilter(string? filter)
    {
        if (!string.IsNullOrWhiteSpace(filter)) EnabledFilter = filter!;
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    partial void OnHideDisabledChanged(bool value)
    {
        // Keep the old "hide disabled by default" setting meaningful: it selects the
        // Enabled-only filter, which the user can still change per tab afterwards.
        var target = value ? FilterEnabled : FilterAll;
        if (EnabledFilter == target) ApplyFilter();
        else EnabledFilter = target;
    }

    partial void OnEnabledFilterChanged(string value) => ApplyFilter();
    partial void OnSelectedCategoryChanged(CategoryFilterViewModel? value) => ApplyFilter();
    partial void OnSortModeChanged(string value) => ApplyFilter();

    public void Load(IEnumerable<ModEntry> entries)
    {
        AllItems.Clear();
        Categories.Clear();
        Categories.Add(new CategoryFilterViewModel("All", isAll: true));

        foreach (var entry in entries)
        {
            var item = new ModItemViewModel(entry, _openInFileManager, _copyPath);
            item.ToggleRequested += (_, enabled) => _toggleHandler(item, enabled);
            AllItems.Add(item);
        }

        // Categories can come from subfolders or from name rules (e.g. MX1OEM_, 85cc_).
        foreach (var group in AllItems
                     .Where(i => !string.IsNullOrEmpty(i.Category))
                     .GroupBy(i => i.Category)
                     .OrderByDescending(g => g.Count())
                     .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
        {
            Categories.Add(new CategoryFilterViewModel(group.Key) { Count = group.Count() });
        }

        Categories[0].Count = AllItems.Count;
        SelectedCategory = Categories[0];
        OnPropertyChanged(nameof(HasCategories));
        RecomputeCounts();
        ApplyFilter();
    }

    public void ApplyFilter()
    {
        IEnumerable<ModItemViewModel> query = AllItems;

        query = EnabledFilter switch
        {
            FilterEnabled => query.Where(i => i.IsEnabled),
            FilterDisabled => query.Where(i => !i.IsEnabled),
            _ => query
        };

        if (SelectedCategory is { IsAll: false } category)
        {
            query = query.Where(i => string.Equals(i.Category, category.Name, StringComparison.OrdinalIgnoreCase));
        }

        var search = SearchText.Trim();
        if (search.Length > 0)
        {
            query = query.Where(i =>
                i.Name.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                i.BaseName.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                (i.Subtitle?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false) ||
                i.Category.Contains(search, StringComparison.OrdinalIgnoreCase));
        }

        query = SortMode switch
        {
            "Name (Z-A)" => query.OrderByDescending(i => i.Name, StringComparer.OrdinalIgnoreCase),
            "Category" => query
                .OrderBy(i => string.IsNullOrEmpty(i.Category) ? "\uffff" : i.Category, StringComparer.OrdinalIgnoreCase)
                .ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase),
            "Largest" => query.OrderByDescending(i => i.Entry.SizeBytes),
            "Newest" => query.OrderByDescending(i => LastWrite(i)),
            _ => query.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
        };

        FilteredItems.Clear();
        foreach (var item in query) FilteredItems.Add(item);

        OnPropertyChanged(nameof(VisibleCount));
        OnPropertyChanged(nameof(EmptyMessage));
        OnPropertyChanged(nameof(IsEmpty));
    }

    public int VisibleCount => FilteredItems.Count;
    public bool IsEmpty => FilteredItems.Count == 0;

    public string EmptyMessage => AllItems.Count == 0
        ? $"No {Title.ToLowerInvariant()} found in this folder."
        : EnabledFilter == FilterDisabled
            ? "No disabled mods match the current search/filter."
            : EnabledFilter == FilterEnabled
                ? "No enabled mods match the current search/filter."
                : "Nothing matches the current search/filter.";

    public void RecomputeCounts()
    {
        OnPropertyChanged(nameof(TotalCount));
        if (Categories.Count == 0) return;

        // Category chips are ordered by count when loaded, so keep their numbers current
        // after toggles/removals instead of leaving the initial counts on screen.
        Categories[0].Count = AllItems.Count;
        foreach (var category in Categories.Skip(1))
        {
            category.Count = AllItems.Count(i =>
                string.Equals(i.Category, category.Name, StringComparison.OrdinalIgnoreCase));
        }
    }

    public IEnumerable<ModItemViewModel> SelectedItems => AllItems.Where(i => i.IsSelected);

    [RelayCommand]
    private void SelectAll()
    {
        foreach (var item in FilteredItems) item.IsSelected = true;
    }

    [RelayCommand]
    private void ClearSelection()
    {
        foreach (var item in AllItems) item.IsSelected = false;
    }

    private static DateTime LastWrite(ModItemViewModel item)
    {
        try
        {
            return item.Entry.Kind == ModKind.PkzArchive
                ? new FileInfo(item.Entry.Path).LastWriteTimeUtc
                : Directory.GetLastWriteTimeUtc(item.Entry.Path);
        }
        catch (Exception)
        {
            return DateTime.MinValue;
        }
    }
}
