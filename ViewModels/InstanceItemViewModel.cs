using Avalonia.Threading;
using Kokiri_Save_Manager.Core.IO;
using Kokiri_Save_Manager.Core.Logging;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Avalonia.Media.Imaging;
using Kokiri_Save_Manager.Core.Models;
using Kokiri_Save_Manager.Core.Services;

namespace Kokiri_Save_Manager.ViewModels;

/// <summary>Actions an instance card can trigger; implemented by the main window's view model.</summary>
public interface IInstanceActions
{
    Task LaunchAsync(InstanceItemViewModel item);
    Task BackupInstanceAsync(InstanceItemViewModel item);
    Task BackupSlotAsync(InstanceItemViewModel item, SlotItemViewModel slot);
    string SlotBackupCountdown(InstanceItemViewModel item, string slotId);
    Task ClearSlotAsync(InstanceItemViewModel item, SlotItemViewModel slot);
    Task OpenSlotFolderAsync(InstanceItemViewModel item, SlotItemViewModel slot);

    /// <summary>False while another action (backup, clearing …) runs.</summary>
    bool IsIdle { get; }

    /// <summary>False while a backup runs and shortly after (spam protection).</summary>
    bool CanBackup { get; }
    Task LoadFromBackupAsync(InstanceItemViewModel item);
    Task TransferFromAsync(InstanceItemViewModel item);
    Task EditInstanceAsync(InstanceItemViewModel item);
    Task RemoveInstanceAsync(InstanceItemViewModel item);
    Task OpenSaveFolderAsync(InstanceItemViewModel item);
    Task OpenBackupsAsync(InstanceItemViewModel item);
}

/// <summary>One instance card in the main window, with its expandable slot tiles.</summary>
public partial class InstanceItemViewModel(GameInstance instance, InstanceInspector inspector, BackupService backups,
    IInstanceActions actions, SlotViewOptions view) : ViewModelBase, ISlotActions
{
    private bool _ownChecked;          // check state while no slot is visible to derive it from
    private bool _suppressSlotEvents;  // while several slots change at once

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Name), nameof(SavesPath), nameof(TagLabel), nameof(ExePath), nameof(HasExePath))]
    public partial GameInstance Instance { get; set; } = instance;

    [ObservableProperty]
    public partial bool IsLoading { get; set; } = true;

    [ObservableProperty]
    public partial string SlotCountText { get; set; } = "Reading saves …";

    [ObservableProperty]
    public partial string LastSavedText { get; set; } = "";

    [ObservableProperty]
    public partial string LastBackupText { get; set; } = "";

    [ObservableProperty]
    public partial bool HasBackup { get; set; }

    /// <summary>Backups of this instance that failed their last checksum check.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDamagedBackups), nameof(DamagedBackupText))]
    public partial int DamagedBackupCount { get; set; }

    public bool HasDamagedBackups => DamagedBackupCount > 0;
    public string DamagedBackupText => DamagedBackupCount == 1 ? "Backup damaged" : $"{DamagedBackupCount} backups damaged";

    /// <summary>Re-reads which backups of this instance failed their last check.</summary>
    public void UpdateBackupHealth() => DamagedBackupCount = backups.CountDamaged(Instance);

    [ObservableProperty]
    public partial bool HasProblem { get; set; }

    [ObservableProperty]
    public partial string ProblemText { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ExpandText))]
    public partial bool IsExpanded { get; set; }

    /// <summary>All slots of the instance.</summary>
    public ObservableCollection<SlotItemViewModel> Slots { get; } = [];

    /// <summary>The slots shown as tiles: filtered and sorted by the shared <see cref="SlotViewOptions"/>.</summary>
    public ObservableCollection<SlotItemViewModel> VisibleSlots { get; } = [];

    public bool HasSlots => Slots.Count > 0;
    public bool AllSlotsHidden => Slots.Count > 0 && VisibleSlots.Count == 0;
    public int HiddenSlotCount => Slots.Count - VisibleSlots.Count;
    public bool HasLastSaved => LastSavedText.Length > 0;

    public string ExpandText => IsExpanded ? "Hide slots"
        : HiddenSlotCount > 0 ? $"Show {VisibleSlots.Count} of {Slots.Count} slots"
        : Slots.Count switch { 0 => "Show slots", 1 => "Show 1 slot", var n => $"Show {n} slots" };

    /// <summary>Raised when the check state of the instance or any of its slots changed.</summary>
    public event Action? SelectionChanged;

    public string Name => Instance.Name;
    public string SavesPath => Instance.SavesPath;
    public string TagLabel => Instance.TagLabel;
    public string? ExePath => Instance.ExePath;
    public bool HasExePath => !string.IsNullOrEmpty(Instance.ExePath);

    /// <summary>Icon of the instance's executable; the card shows the controller symbol when there is none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasExeIcon))]
    public partial Bitmap? ExeIcon { get; set; }

    public bool HasExeIcon => ExeIcon is not null;

    /// <summary>
    /// <c>true</c>: all visible slots checked, <c>false</c>: none, <c>null</c>: some.
    /// Checking the instance checks all of its visible slots.
    /// </summary>
    public bool? IsChecked
    {
        get
        {
            if (VisibleSlots.Count == 0)
                return _ownChecked;
            if (VisibleSlots.All(s => s.IsChecked))
                return true;
            return VisibleSlots.Any(s => s.IsChecked) ? null : false;
        }
        set
        {
            var check = value == true;
            _ownChecked = check;
            _suppressSlotEvents = true;
            foreach (var slot in VisibleSlots)
                slot.IsChecked = check;
            _suppressSlotEvents = false;
            RaiseSelectionChanged();
        }
    }

    /// <summary>Ids of the checked slots (hidden slots are never checked).</summary>
    public IReadOnlyList<string> CheckedSlotIds => Slots.Where(s => s.IsChecked).Select(s => s.Id).ToList();

    // ---- Card actions (forwarded to the main window) ----
    [RelayCommand] private Task Launch() => actions.LaunchAsync(this);
    [RelayCommand(CanExecute = nameof(CanBackup))] private Task Backup() => actions.BackupInstanceAsync(this);
    private bool CanBackup() => actions.CanBackup;

    // ---- Slot context menu ----
    Task ISlotActions.BackupSlotAsync(SlotItemViewModel slot) => actions.BackupSlotAsync(this, slot);
    bool ISlotActions.CanBackup => actions.CanBackup;
    string ISlotActions.BackupCountdown(SlotItemViewModel slot) => actions.SlotBackupCountdown(this, slot.Id);
    Task ISlotActions.ClearSlotAsync(SlotItemViewModel slot) => actions.ClearSlotAsync(this, slot);
    bool ISlotActions.CanClear => actions.IsIdle;
    Task ISlotActions.OpenFolderAsync(SlotItemViewModel slot) => actions.OpenSlotFolderAsync(this, slot);

    /// <summary>The backup buttons of the card and of its slots' context menus follow the spam protection.</summary>
    public void NotifyBackupAvailability()
    {
        BackupCommand.NotifyCanExecuteChanged();
        foreach (var slot in Slots)
            slot.RefreshBackupMenu();
    }
    [RelayCommand] private Task LoadFromBackup() => actions.LoadFromBackupAsync(this);
    [RelayCommand] private Task TransferFrom() => actions.TransferFromAsync(this);
    [RelayCommand] private Task Edit() => actions.EditInstanceAsync(this);
    [RelayCommand] private Task Remove() => actions.RemoveInstanceAsync(this);
    [RelayCommand] private Task OpenSaveFolder() => actions.OpenSaveFolderAsync(this);
    [RelayCommand] private Task OpenBackups() => actions.OpenBackupsAsync(this);

    /// <summary>The save folder could not be read (not just "no slots yet").</summary>
    public bool ScanFailed { get; private set; }

    /// <summary>Full path of the save folder, if it could be determined.</summary>
    public string? SaveDirectory { get; private set; }

    /// <summary>Re-applies filter and sort. Slots that become hidden are unchecked.</summary>
    public void ApplyView()
    {
        var visible = view.Apply(Slots).ToList();
        _suppressSlotEvents = true;
        foreach (var hidden in Slots.Except(visible))
            hidden.IsChecked = false;
        if (!VisibleSlots.SequenceEqual(visible))
        {
            VisibleSlots.Clear();
            foreach (var slot in visible)
                VisibleSlots.Add(slot);
        }
        _suppressSlotEvents = false;

        OnPropertyChanged(nameof(AllSlotsHidden));
        OnPropertyChanged(nameof(HiddenSlotCount));
        OnPropertyChanged(nameof(ExpandText));
        RaiseSelectionChanged();
    }

    public async Task RefreshAsync()
    {
        var current = Instance;
        var wasFullyChecked = IsChecked == true;
        var checkedIds = CheckedSlotIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        IsLoading = true;

        // Read everything (including decoding the thumbnails) off the UI thread.
        var (snapshot, slots, latestBackup, icon) = await Task.Run(() =>
        {
            var snap = inspector.Inspect(current);
            return (snap, snap.Slots.Select(s => new SlotItemViewModel(s, this)).ToList(), backups.ListBackups(current).FirstOrDefault(),
                ExeIconLoader.Load(current.ExePath));
        });
        ExeIcon = icon;

        _suppressSlotEvents = true;
        foreach (var old in Slots)
            old.PropertyChanged -= OnSlotPropertyChanged;
        Slots.Clear();
        foreach (var slot in slots)
        {
            slot.IsChecked = wasFullyChecked || checkedIds.Contains(slot.Id);
            slot.PropertyChanged += OnSlotPropertyChanged;
            Slots.Add(slot);
        }
        _suppressSlotEvents = false;
        OnPropertyChanged(nameof(HasSlots));

        var scan = snapshot.Scan;
        SaveDirectory = scan.SaveDirectory;
        Watch(scan.SaveDirectory);
        ScanFailed = !scan.IsOk;
        HasProblem = !scan.IsOk || slots.Count == 0;
        ProblemText = !scan.IsOk ? scan.StatusMessage
            : slots.Count == 0 ? (scan.Files.Count == 0 ? "The save folder is empty." : "No slots found yet.")
            : "";
        SlotCountText = slots.Count == 1 ? "1 slot" : $"{slots.Count} slots";

        _latestSave = slots.Max(s => s.SavedAt);
        _latestBackup = latestBackup?.Manifest.CreatedAt.LocalDateTime;
        HasBackup = latestBackup is not null;
        UpdateTimeTexts();
        IsLoading = false;
        UpdateBackupHealth();
        ApplyView();
    }

    // ---- Watching the save folder: a save of the game refreshes the card by itself ----

    private SaveWatcher? _watcher;

    /// <summary>Raised on the UI thread when save files of this instance changed on disk (e.g. the game saved).</summary>
    public event Action<InstanceItemViewModel>? SavesChanged;

    private void Watch(string? directory)
    {
        if (_watcher is not null && directory is not null && PathUtil.PathsEqual(_watcher.Directory, directory))
            return;
        StopWatching();
        if (directory is null || !Directory.Exists(directory))
            return;
        try
        {
            _watcher = new SaveWatcher(directory);
            _watcher.Changed += () => Dispatcher.UIThread.Post(() => SavesChanged?.Invoke(this));
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or PlatformNotSupportedException or UnauthorizedAccessException)
        {
            Log.Warning("Watch", $"Changes in {directory} cannot be watched - use Refresh after saving", ex);
        }
    }

    /// <summary>Stops watching (the instance was removed).</summary>
    public void StopWatching()
    {
        _watcher?.Dispose();
        _watcher = null;
    }

    /// <summary>The save time of every slot – compared after a change to find the slots the game has just saved.</summary>
    public IReadOnlyDictionary<string, DateTime?> SaveTimes() =>
        Slots.ToDictionary(s => s.Id, s => s.SavedAt, StringComparer.OrdinalIgnoreCase);

    private DateTime? _latestSave;
    private DateTime? _latestBackup;

    /// <summary>Exact times for the tooltips of the "Last saved" / "Latest backup" chips.</summary>
    public string LastSavedTooltip => _latestSave is { } t ? $"Last saved {DateDisplay.Exact(t)}" : "";
    public string LastBackupTooltip => _latestBackup is { } t ? $"Latest backup {DateDisplay.Exact(t)}" : "There is no backup of this instance yet";

    private void UpdateTimeTexts()
    {
        LastSavedText = _latestSave is { } saved ? $"Last saved {DateDisplay.Format(saved)}" : "";
        LastBackupText = _latestBackup is { } backup ? $"Latest backup {DateDisplay.Format(backup)}" : "No backup yet";
        OnPropertyChanged(nameof(HasLastSaved));
        OnPropertyChanged(nameof(LastSavedTooltip));
        OnPropertyChanged(nameof(LastBackupTooltip));
    }

    /// <summary>Relative times ("5 minutes ago") get old, and the date format can change: re-format all times.</summary>
    public void RefreshTimes()
    {
        UpdateTimeTexts();
        foreach (var slot in Slots)
            slot.RefreshTimes();
    }

    private void OnSlotPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SlotItemViewModel.IsChecked) || _suppressSlotEvents)
            return;
        RaiseSelectionChanged();
    }

    private void RaiseSelectionChanged()
    {
        OnPropertyChanged(nameof(IsChecked));
        SelectionChanged?.Invoke();
    }
}
