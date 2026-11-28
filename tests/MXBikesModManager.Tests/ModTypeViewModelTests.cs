using MXBikesModManager.Models;
using MXBikesModManager.ViewModels;
using Xunit;

namespace MXBikesModManager.Tests;

public class ModTypeViewModelTests
{
    private static ModTypeConfig Type() => new() { Key = "bikes", Folder = "bikes", Title = "Bikes" };

    private static ModEntry Entry(ModTypeConfig type, string baseName, string category, long size = 0) => new()
    {
        BaseName = baseName,
        Type = type,
        Kind = ModKind.PkzArchive,
        Category = category,
        Path = Path.Combine("/tmp", baseName + ".pkz"),
        SizeBytes = size
    };

    private static ModTypeViewModel ViewModel(ModTypeConfig type) =>
        new(type, (_, _) => true, _ => { }, _ => { });

    [Fact]
    public void Categories_are_sorted_by_count_and_filter_the_grid()
    {
        var type = Type();
        var vm = ViewModel(type);

        vm.Load(new[]
        {
            Entry(type, "mx1_a", "MX1", 10),
            Entry(type, "mx1_b", "MX1", 20),
            Entry(type, "eighty_five", "85cc", 30),
            Entry(type, "other", "Other", 5)
        });

        // "All" + three categories, biggest first.
        Assert.Equal(4, vm.Categories.Count);
        Assert.Equal("All", vm.Categories[0].Name);
        Assert.Equal(4, vm.Categories[0].Count);
        Assert.Equal("MX1", vm.Categories[1].Name);
        Assert.Equal(2, vm.Categories[1].Count);
        Assert.True(vm.HasCategories);

        vm.SelectedCategory = vm.Categories[1];
        Assert.Equal(2, vm.FilteredItems.Count);
        Assert.All(vm.FilteredItems, i => Assert.Equal("MX1", i.Category));
    }

    [Fact]
    public void Category_sort_groups_mods_by_category()
    {
        var type = Type();
        var vm = ViewModel(type);

        vm.Load(new[]
        {
            Entry(type, "z_mx1", "MX1", 10),
            Entry(type, "a_other", "Other", 20),
            Entry(type, "m_85cc", "85cc", 30)
        });

        vm.SortMode = "Category";

        Assert.Equal(
            new[] { "85cc", "MX1", "Other" },
            vm.FilteredItems.Select(i => i.Category));
    }

    [Fact]
    public void Count_changes_notify_the_chip_text_and_recompute_updates_each_category()
    {
        var category = new CategoryFilterViewModel("MX1");
        var raised = new List<string?>();
        category.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        category.Count = 5;

        Assert.Equal("5", category.CountText);
        Assert.Contains(nameof(CategoryFilterViewModel.CountText), raised);

        var type = Type();
        var vm = ViewModel(type);
        vm.Load(new[]
        {
            Entry(type, "mx1_a", "MX1"),
            Entry(type, "mx1_b", "MX1"),
            Entry(type, "other", "Other")
        });

        vm.AllItems.Remove(vm.AllItems.Single(i => i.BaseName == "mx1_b"));
        vm.RecomputeCounts();

        Assert.Equal(2, vm.Categories[0].Count);
        Assert.Equal(1, vm.Categories.Single(c => c.Name == "MX1").Count);
    }

    [Fact]
    public void Uncategorised_mods_do_not_produce_a_chip()
    {
        var type = Type();
        var vm = ViewModel(type);

        vm.Load(new[] { Entry(type, "plain", string.Empty) });

        Assert.Single(vm.Categories);
        Assert.False(vm.HasCategories);
        Assert.Single(vm.FilteredItems);
    }

    [Fact]
    public void Enabled_state_filter_can_show_only_disabled_mods()
    {
        var type = Type();
        var vm = ViewModel(type);

        var enabled = Entry(type, "enabled_mod", string.Empty);
        var disabled = Entry(type, "disabled_mod", string.Empty);
        disabled.IsEnabled = false;

        vm.Load(new[] { enabled, disabled });

        Assert.Equal(2, vm.FilteredItems.Count);

        vm.EnabledFilter = ModTypeViewModel.FilterDisabled;
        Assert.Single(vm.FilteredItems);
        Assert.Equal("disabled_mod", vm.FilteredItems[0].BaseName);

        vm.EnabledFilter = ModTypeViewModel.FilterEnabled;
        Assert.Single(vm.FilteredItems);
        Assert.Equal("enabled_mod", vm.FilteredItems[0].BaseName);

        vm.EnabledFilter = ModTypeViewModel.FilterAll;
        Assert.Equal(2, vm.FilteredItems.Count);
    }

    [Fact]
    public void Enabled_state_filter_combines_with_search_and_category()
    {
        var type = Type();
        var vm = ViewModel(type);

        var disabledMatching = Entry(type, "mx1_disabled", "MX1");
        disabledMatching.IsEnabled = false;
        var disabledOther = Entry(type, "other_disabled", "Other");
        disabledOther.IsEnabled = false;
        var enabledMatching = Entry(type, "mx1_enabled", "MX1");

        vm.Load(new[] { disabledMatching, disabledOther, enabledMatching });
        vm.EnabledFilter = ModTypeViewModel.FilterDisabled;
        vm.SearchText = "mx1";

        Assert.Single(vm.FilteredItems);
        Assert.Equal("mx1_disabled", vm.FilteredItems[0].BaseName);
        Assert.False(vm.IsEmpty);

        vm.SearchText = "nope";
        Assert.True(vm.IsEmpty);
        Assert.Contains("disabled", vm.EmptyMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Hide_disabled_default_selects_the_enabled_only_filter()
    {
        var type = Type();
        var vm = ViewModel(type);

        var on = Entry(type, "on", string.Empty);
        var off = SetDisabled(Entry(type, "off", string.Empty));
        vm.Load(new[] { on, off });

        vm.HideDisabled = true;

        Assert.Equal(ModTypeViewModel.FilterEnabled, vm.EnabledFilter);
        Assert.Single(vm.FilteredItems);

        vm.HideDisabled = false;

        Assert.Equal(ModTypeViewModel.FilterAll, vm.EnabledFilter);
        Assert.Equal(2, vm.FilteredItems.Count);
    }

    private static ModEntry SetDisabled(ModEntry entry)
    {
        entry.IsEnabled = false;
        return entry;
    }

    [Fact]
    public void Command_helpers_switch_sort_mode_and_enabled_filter()
    {
        var type = Type();
        var vm = ViewModel(type);
        vm.Load(new[] { Entry(type, "a", string.Empty) });

        vm.SetSortModeCommand.Execute("Largest");
        Assert.Equal("Largest", vm.SortMode);

        vm.SetEnabledFilterCommand.Execute(ModTypeViewModel.FilterDisabled);
        Assert.Equal(ModTypeViewModel.FilterDisabled, vm.EnabledFilter);
    }
}
