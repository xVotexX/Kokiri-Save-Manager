using Avalonia.Threading;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Kokiri_Save_Manager.Core;
using Kokiri_Save_Manager.Core.IO;
using Kokiri_Save_Manager.Core.Logging;
using Kokiri_Save_Manager.Core.Models;
using Kokiri_Save_Manager.Core.Services;
using Kokiri_Save_Manager.Services;

namespace Kokiri_Save_Manager.ViewModels;

public partial class MainViewModel : ViewModelBase, IInstanceActions
{
    private readonly ConfigStore _config;
    private readonly SaveFileLocator _locator;
    private readonly InstanceInspector _inspector;
    private readonly BackupService _backups;
    private readonly TransferService _transfers;
    private readonly IDialogService _dialogs;
    private readonly IThemeService _theme;
    private readonly UpdateService _updates;
    private readonly DispatcherTimer _clock;

    public MainViewModel(ConfigStore config, SaveFileLocator locator, InstanceInspector inspector,
        BackupService backups, TransferService transfers, IDialogService dialogs, IThemeService theme,
        UpdateService? updates = null)
    {
        _updates = updates ?? new UpdateService();
        _config = config;
        _locator = locator;
        _inspector = inspector;
        _backups = backups;
        _transfers = transfers;
        _dialogs = dialogs;
        _theme = theme;
        LogPanel = new LogViewModel(dialogs);
        DisplaySettings.Current.Load(config.Config);
        // Relative times ("5 minutes ago") are re-formatted every minute.
        _clock = new DispatcherTimer(TimeSpan.FromMinutes(1), DispatcherPriority.Background, (_, _) => RefreshTimes());
        _clock.Start();
        ThemeMode = ThemeModes.Normalize(config.Config.Theme);
        View = new SlotViewOptions(config.Config.SlotView);
        View.Changed += OnViewChanged;

        foreach (var instance in config.Config.Instances)
            Instances.Add(CreateItem(instance));
        Instances.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasInstances));
            OnSelectionChanged();
            BackupAllCommand.NotifyCanExecuteChanged();
            OpenTransferCommand.NotifyCanExecuteChanged();
        };
        // A damaged backup (found by any check) shows up on its instance card.
        _backups.HealthChanged += () => Dispatcher.UIThread.Post(() =>
        {
            foreach (var item in Instances)
                item.UpdateBackupHealth();
        });
        _ = StartAsync();
    }

    private async Task StartAsync()
    {
        await RefreshAsync();
        await CheckBackupsAtStartAsync();
        await CheckForUpdateAtStartAsync();
    }

    /// <summary>The status text is a warning (warning sign instead of the info symbol); any new text resets it.</summary>
    [ObservableProperty]
    public partial bool StatusIsWarning { get; set; }

    partial void OnStatusMessageChanged(string value) => StatusIsWarning = false;

    private void ShowStatusWarning(string text)
    {
        StatusMessage = text;
        StatusIsWarning = true;
    }

    /// <summary>App-wide display settings (header scenery …).</summary>
    public DisplaySettings Display => DisplaySettings.Current;

    /// <summary>The session log (LOG button in the status bar).</summary>
    public LogViewModel LogPanel { get; }

    /// <summary>Badge next to the title, e.g. "v0.1.0 Beta".</summary>
    public string VersionText => AppInfo.DisplayVersion;

    public ObservableCollection<InstanceItemViewModel> Instances { get; } = [];
    public bool HasInstances => Instances.Count > 0;

    /// <summary>Filter and sort of the slot tiles, shared by all instance cards and stored in the config.</summary>
    public SlotViewOptions View { get; }

    private void OnViewChanged()
    {
        foreach (var item in Instances)
            item.ApplyView();
        _config.Config.SlotView = View.ToSettings();
        _ = _config.SaveAsync();
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(BackupCheckedCommand), nameof(BackupAllCommand), nameof(OpenTransferCommand), nameof(OpenSettingsCommand))]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string StatusMessage { get; set; } = "Ready.";

    // ---- Selection (checked slots / instances) ----

    /// <summary>Number of checked slots over all instances.</summary>
    public int CheckedSlotCount => Instances.Sum(i => i.CheckedSlotIds.Count);

    /// <summary>Instances that are fully checked (only those can be removed).</summary>
    public int CheckedInstanceCount => Instances.Count(i => i.IsChecked == true);

    public bool HasSelection => CheckedSlotCount > 0 || CheckedInstanceCount > 0;

    public string BackupCheckedText => CheckedSlotCount switch
    {
        0 => "Back up selected",
        1 => "Back up 1 slot",
        var n => $"Back up {n} slots",
    } + CountdownSuffix(BackupTrigger.Selected);

    public string BackupAllText => "Back up all" + CountdownSuffix(BackupTrigger.All);

    /// <summary>" (2s)" on the button that started the backup, while its cooldown runs.</summary>
    private string CountdownSuffix(BackupTrigger button) =>
        IsBackupCoolingDown && _cooldownTrigger == button && CooldownSecondsLeft > 0 ? $" ({CooldownSecondsLeft}s)" : "";

    private void OnSelectionChanged()
    {
        OnPropertyChanged(nameof(CheckedSlotCount));
        OnPropertyChanged(nameof(CheckedInstanceCount));
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(BackupCheckedText));
        RemoveCheckedInstancesCommand.NotifyCanExecuteChanged();
        BackupCheckedCommand.NotifyCanExecuteChanged();
        ClearSelectionCommand.NotifyCanExecuteChanged();
        SelectAllCommand.NotifyCanExecuteChanged();
    }

    private void RefreshTimes()
    {
        foreach (var item in Instances)
            item.RefreshTimes();
    }

    // ---- Theme ----

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsThemeSystem), nameof(IsThemeLight), nameof(IsThemeDark))]
    public partial string ThemeMode { get; set; }

    public bool IsThemeSystem => ThemeMode == ThemeModes.System;
    public bool IsThemeLight => ThemeMode == ThemeModes.Light;
    public bool IsThemeDark => ThemeMode == ThemeModes.Dark;

    [RelayCommand]
    private async Task CycleThemeAsync()
    {
        ThemeMode = ThemeMode switch
        {
            ThemeModes.System => ThemeModes.Dark,
            ThemeModes.Dark => ThemeModes.Light,
            _ => ThemeModes.System,
        };
        _theme.Apply(ThemeMode);
        Log.Info("Settings", $"Theme: {ThemeMode}");
        _config.Config.Theme = ThemeMode;
        await _config.SaveAsync();
    }

    // ---- Instances ----

    private IReadOnlyList<GameInstance> AllInstances => Instances.Select(i => i.Instance).ToList();

    private InstanceItemViewModel CreateItem(GameInstance instance)
    {
        var item = new InstanceItemViewModel(instance, _inspector, _backups, this, View);
        item.SelectionChanged += OnSelectionChanged;
        item.SavesChanged += OnSavesChanged;
        return item;
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        await Task.WhenAll(Instances.Select(i => i.RefreshAsync()));
        Log.Info("Saves", $"Read {Instances.Count} instance(s): {Instances.Sum(i => i.Slots.Count)} slot(s).");
        foreach (var item in Instances.Where(i => i.HasProblem))
        {
            if (item.ScanFailed)
                Log.Warning("Saves", $"\"{item.Name}\": {item.ProblemText} ({item.SavesPath})");
            else
                Log.Info("Saves", $"\"{item.Name}\": {item.ProblemText}");
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void ClearSelection()
    {
        foreach (var item in Instances)
            item.IsChecked = false;
    }

    private bool CanSelectAll() => Instances.Any(i => i.IsChecked != true);

    /// <summary>Checks every instance, i.e. all of their visible slots.</summary>
    [RelayCommand(CanExecute = nameof(CanSelectAll))]
    private void SelectAll()
    {
        foreach (var item in Instances)
            item.IsChecked = true;
    }

    [RelayCommand]
    private async Task AddInstanceAsync()
    {
        var result = await _dialogs.ShowInstanceEditorAsync(new InstanceEditorViewModel(_dialogs, _locator, AllInstances));
        if (result is null)
            return;

        await _config.AddOrUpdateInstanceAsync(result);
        var item = CreateItem(result);
        item.IsExpanded = true;
        Instances.Add(item);
        await item.RefreshAsync();
        StatusMessage = $"Instance \"{result.Name}\" added.";
        Log.Info("Instances", $"Added \"{result.Name}\" ({result.TagLabel}) | saves: {result.SavesPath}" +
                              (result.ExePath is { } addedExe ? $" | program: {addedExe}" : ""));

        // Safety first: keep the state the saves had when the instance was added.
        if (_config.Config.AutoBackupNewInstances && item.HasSlots)
            await BackupAsync([(item, null)], BackupService.Reasons.NewInstance, automatic: true);
    }

    public async Task EditInstanceAsync(InstanceItemViewModel item)
    {
        var result = await _dialogs.ShowInstanceEditorAsync(new InstanceEditorViewModel(_dialogs, _locator, AllInstances, item.Instance));
        if (result is null)
            return;

        await _config.AddOrUpdateInstanceAsync(result);
        item.Instance = result;
        await item.RefreshAsync();
        StatusMessage = $"Instance \"{result.Name}\" saved.";
        Log.Info("Instances", $"Saved \"{result.Name}\" ({result.TagLabel}) | saves: {result.SavesPath}" +
                              (result.ExePath is { } savedExe ? $" | program: {savedExe}" : ""));
    }

    public Task RemoveInstanceAsync(InstanceItemViewModel item) => RemoveAsync([item]);

    private bool HasCheckedInstances() => CheckedInstanceCount > 0;

    /// <summary>
    /// Removes all instances whose checkbox is fully checked (all slots checked, or no slots at all).
    /// Partly checked instances stay – their slot checks only affect backups.
    /// </summary>
    [RelayCommand(CanExecute = nameof(HasCheckedInstances))]
    private Task RemoveCheckedInstancesAsync() => RemoveAsync(Instances.Where(i => i.IsChecked == true).ToList());

    private async Task RemoveAsync(IReadOnlyList<InstanceItemViewModel> items)
    {
        if (items.Count == 0)
            return;

        var question = items.Count == 1
            ? $"Remove the instance \"{items[0].Name}\" from the list?"
            : $"Remove these {items.Count} instances from the list?\n\n" + string.Join("\n", items.Select(i => "  • " + i.Name));
        var confirmed = await _dialogs.ConfirmAsync("Remove instances",
            question + "\n\nNO files will be deleted – neither saves nor backups.", "Remove");
        if (!confirmed)
            return;

        await _config.RemoveInstancesAsync(items.Select(i => i.Instance.Id));
        foreach (var item in items)
        {
            item.SelectionChanged -= OnSelectionChanged;
            item.SavesChanged -= OnSavesChanged;
            item.StopWatching();
            Instances.Remove(item);
        }
        StatusMessage = items.Count == 1 ? $"Instance \"{items[0].Name}\" removed." : $"{items.Count} instances removed.";
        foreach (var removed in items)
            Log.Info("Instances", $"Removed \"{removed.Name}\" from the list (no files were deleted).");
    }

    // ---- Launch ----

    /// <summary>Starts the instance's program. If it is already running, only a message is shown.</summary>
    public async Task LaunchAsync(InstanceItemViewModel item)
    {
        if (item.ExePath is not { Length: > 0 } exe)
            return;
        try
        {
            var result = await Task.Run(() => GameLauncher.Start(exe));
            if (result == LaunchResult.AlreadyRunning)
            {
                await _dialogs.ShowMessageAsync("Already running", $"{Path.GetFileName(exe)} of \"{item.Name}\" is already running.");
                return;
            }
            StatusMessage = $"\"{item.Name}\" started.";
        }
        catch (Exception ex) when (ex is FileNotFoundException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Log.Error("Launch", $"\"{item.Name}\" could not be started ({exe})", ex);
            await _dialogs.ShowMessageAsync("Start failed",
                $"\"{item.Name}\" could not be started:\n{PathText.NoBreak(exe)}\n\n{ex.Message}");
        }
    }

    // ---- Transfer ----

    [RelayCommand(CanExecute = nameof(CanRunBulk))]
    private Task OpenTransferAsync() => ShowTransferAsync(null);

    public Task TransferFromAsync(InstanceItemViewModel item) => ShowTransferAsync(item.Instance);

    private async Task ShowTransferAsync(GameInstance? source)
    {
        if (Instances.Count < 2)
        {
            await _dialogs.ShowMessageAsync("Transfer", "A transfer needs at least two instances. Add another instance first.");
            return;
        }

        var vm = new TransferViewModel(_dialogs, _transfers, _inspector, _backups, AllInstances, source)
        {
            BlockWhenTargetRunning = _config.Config.BlockWhileRunning,
        };
        using var writing = OwnWrites(); // the transfer writes into save folders – not a new save of the game
        await _dialogs.ShowTransferAsync(vm);
        if (vm.AnythingChanged)
            await RefreshAsync();
    }

    // ---- Settings ----

    [RelayCommand(CanExecute = nameof(IsNotBusy))]
    private async Task OpenSettingsAsync()
    {
        var vm = new SettingsViewModel(_config, _backups, _dialogs, _theme);
        await _dialogs.ShowSettingsAsync(vm);

        ThemeMode = ThemeModes.Normalize(_config.Config.Theme);
        if (vm.SettingsReset)
            View.Load(_config.Config.SlotView);
        RefreshTimes(); // the date format may have changed
        if (vm.Summary is not null)
            StatusMessage = vm.Summary;
        // A new backup folder or deleted backups change the "Latest backup" info of the cards.
        if (vm.Saved || vm.BackupsDeleted || vm.SettingsReset)
            await RefreshAsync();
    }

    private bool IsNotBusy() => !IsBusy;

    // ---- Folders ----

    [RelayCommand]
    private Task OpenBackupRootAsync() => OpenFolderAsync(_backups.BackupRoot);

    public Task OpenBackupsAsync(InstanceItemViewModel item) => OpenFolderAsync(_backups.GetInstanceBackupDirectory(item.Instance));

    public Task OpenSaveFolderAsync(InstanceItemViewModel item) => OpenFolderAsync(item.SaveDirectory ?? item.SavesPath);

    /// <summary>Context menu of a slot: its slot_XX folder in the live save folder.</summary>
    public Task OpenSlotFolderAsync(InstanceItemViewModel item, SlotItemViewModel slot) => OpenFolderAsync(slot.FolderPath);

    private async Task OpenFolderAsync(string path)
    {
        try
        {
            await _dialogs.OpenFolderAsync(path);
        }
        catch (Exception ex)
        {
            Log.Warning("Folders", $"Could not open {path}", ex);
            await _dialogs.ShowMessageAsync("Open folder", $"Could not open folder:\n{PathText.NoBreak(path)}\n\n{ex.Message}");
        }
    }
}
