using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Kokiri_Save_Manager.Core.Models;

namespace Kokiri_Save_Manager.ViewModels;

public enum SlotSortMode
{
    BySlot,
    NewestFirst,
    OldestFirst,
}

public sealed record SlotSortOption(SlotSortMode Mode, string Label)
{
    public override string ToString() => Label;
}

/// <summary>
/// Filter and sort for the slot tiles of all instance cards. Slots hidden by the filter are never part
/// of a selection: what you see is what a backup or removal acts on.
/// </summary>
public partial class SlotViewOptions : ViewModelBase
{
    public static IReadOnlyList<SlotSortOption> SortOptions { get; } =
    [
        new(SlotSortMode.BySlot, "By slot"),
        new(SlotSortMode.NewestFirst, "Newest first"),
        new(SlotSortMode.OldestFirst, "Oldest first"),
    ];

    public SlotViewOptions(SlotViewSettings? settings = null)
    {
        Sort = SortOptions[0];
        Load(settings ?? new SlotViewSettings());
    }

    /// <summary>Takes over stored settings (e.g. after "Reset all settings").</summary>
    public void Load(SlotViewSettings settings)
    {
        ShowAutosaves = settings.ShowAutosaves;
        ShowManualSaves = settings.ShowManualSaves;
        ShowChild = settings.ShowChild;
        ShowAdult = settings.ShowAdult;
        Sort = SortOptions.FirstOrDefault(o => o.Mode.ToString() == settings.Sort) ?? SortOptions[0];
    }

    /// <summary>Raised whenever a filter or the sort order changes.</summary>
    public event Action? Changed;

    public IReadOnlyList<SlotSortOption> SortChoices => SortOptions;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFiltered))]
    public partial bool ShowAutosaves { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFiltered))]
    public partial bool ShowManualSaves { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFiltered))]
    public partial bool ShowChild { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFiltered))]
    public partial bool ShowAdult { get; set; }

    [ObservableProperty]
    public partial SlotSortOption Sort { get; set; }

    public bool IsFiltered => !(ShowAutosaves && ShowManualSaves && ShowChild && ShowAdult);

    partial void OnShowAutosavesChanged(bool value) => Changed?.Invoke();
    partial void OnShowManualSavesChanged(bool value) => Changed?.Invoke();
    partial void OnShowChildChanged(bool value) => Changed?.Invoke();
    partial void OnShowAdultChanged(bool value) => Changed?.Invoke();
    partial void OnSortChanged(SlotSortOption value) => Changed?.Invoke();

    [RelayCommand]
    private void ResetFilter() => ShowAutosaves = ShowManualSaves = ShowChild = ShowAdult = true;

    /// <summary>Slots without readable data are always shown – there is nothing to filter them by.</summary>
    public bool Matches(SlotItemViewModel slot)
    {
        if (!slot.HasInfo)
            return true;
        if (slot.IsAutoSave ? !ShowAutosaves : !ShowManualSaves)
            return false;
        return slot.EraText switch
        {
            "Child" => ShowChild,
            "Adult" => ShowAdult,
            _ => true,
        };
    }

    /// <summary>Filters and sorts; slots without a save time come last, ties are ordered by slot number.</summary>
    public IEnumerable<SlotItemViewModel> Apply(IEnumerable<SlotItemViewModel> slots)
    {
        var visible = slots.Where(Matches);
        return Sort.Mode switch
        {
            SlotSortMode.NewestFirst => visible.OrderByDescending(s => s.SavedAt.HasValue).ThenByDescending(s => s.SavedAt).ThenBy(s => s.Index),
            SlotSortMode.OldestFirst => visible.OrderByDescending(s => s.SavedAt.HasValue).ThenBy(s => s.SavedAt).ThenBy(s => s.Index),
            _ => visible.OrderBy(s => s.Index),
        };
    }

    public SlotViewSettings ToSettings() => new()
    {
        ShowAutosaves = ShowAutosaves,
        ShowManualSaves = ShowManualSaves,
        ShowChild = ShowChild,
        ShowAdult = ShowAdult,
        Sort = Sort.Mode.ToString(),
    };
}
