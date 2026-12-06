using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Kokiri_Save_Manager.Core.IO;
using Kokiri_Save_Manager.Core.Logging;
using Kokiri_Save_Manager.Core.Models;
using Kokiri_Save_Manager.Core.Services;
using Kokiri_Save_Manager.Services;

namespace Kokiri_Save_Manager.ViewModels;

/// <summary>A theme tile in the settings window.</summary>
public sealed record ThemeChoice(string Mode, string Label);

/// <summary>A date format tile: name and an example.</summary>
public sealed record DateChoice(DateFormatMode Mode, string Label, string Example);

/// <summary>Which new saves are backed up automatically.</summary>
public sealed record NewSaveBackupChoice(NewSaveBackupMode Mode, string Label)
{
    public override string ToString() => Label;
}

/// <summary>How long log files are kept; 0 days = forever.</summary>
public sealed record LogKeepChoice(int Days, string Label)
{
    public override string ToString() => Label;
}

/// <summary>An option of the automatic backup check.</summary>
public sealed record BackupCheckChoice(BackupCheckMode Mode, string Label)
{
    public override string ToString() => Label;
}

/// <summary>
/// Settings window. All settings are edited as a draft and only written (and applied) when the user presses Save.
/// The danger zone (delete backups, reset all settings) acts immediately after two confirmations; exporting a
/// backup opens its own small dialog.
/// </summary>
public partial class SettingsViewModel : ViewModelBase
{
    private readonly ConfigStore _config;
    private readonly BackupService _backups;
    private readonly IDialogService _dialogs;
    private readonly IThemeService _theme;

    // The saved state the draft is compared with.
    private string _savedTheme = "", _savedBackupDirectory = "";
    private DateFormatMode _savedDateFormat;
    private bool _savedCompactTiles, _savedShowPreviews, _savedAutoBackup, _savedBlockWhileRunning, _savedHeaderScenery;
    private BackupCheckMode _savedBackupCheck;
    private int _savedLogKeepDays;
    private NewSaveBackupMode _savedNewSaveBackup;

    public static IReadOnlyList<NewSaveBackupChoice> NewSaveBackupChoices { get; } =
    [
        new(NewSaveBackupMode.Off, "Off"),
        new(NewSaveBackupMode.AutoSaves, "Autosaves only"),
        new(NewSaveBackupMode.ManualSaves, "Manual saves only"),
        new(NewSaveBackupMode.All, "All new saves"),
    ];

    public static IReadOnlyList<LogKeepChoice> LogKeepChoices { get; } =
    [
        new(7, "7 days"),
        new(14, "14 days"),
        new(30, "30 days"),
        new(90, "90 days"),
        new(0, "Forever"),
    ];

    public static IReadOnlyList<BackupCheckChoice> BackupCheckChoices { get; } =
    [
        new(BackupCheckMode.Off, "Off"),
        new(BackupCheckMode.Newest, "Newest backup of each instance"),
        new(BackupCheckMode.All, "All backups"),
    ];

    public static IReadOnlyList<ThemeChoice> ThemeChoices { get; } =
    [
        new(ThemeModes.System, "System"),
        new(ThemeModes.Light, "Light"),
        new(ThemeModes.Dark, "Dark"),
    ];

    public static IReadOnlyList<DateChoice> DateChoices { get; } =
    [
        new(DateFormatMode.Relative, "Relative", "2 hours ago"),
        new(DateFormatMode.System, "System", DateDisplay.Format(DateTime.Now, DateFormatMode.System, DateTime.Now)),
        new(DateFormatMode.Iso, "ISO", DateDisplay.Format(DateTime.Now, DateFormatMode.Iso, DateTime.Now)),
    ];

    public SettingsViewModel(ConfigStore config, BackupService backups, IDialogService dialogs, IThemeService theme)
    {
        _config = config;
        _backups = backups;
        _dialogs = dialogs;
        _theme = theme;
        SelectedTheme = ThemeChoices[0];
        SelectedDateFormat = DateChoices[0];
        SelectedBackupCheck = BackupCheckChoices[1];
        SelectedLogKeep = LogKeepChoices[1];
        SelectedNewSaveBackup = NewSaveBackupChoices.First(n => n.Mode == NewSaveBackupMode.ManualSaves);
        BackupDirectory = "";
        TakeOverSaved();
        RefreshBackupSummary();
    }

    /// <summary>Fills the draft (and the "saved" state it is compared with) from the configuration.</summary>
    private void TakeOverSaved()
    {
        var c = _config.Config;
        _savedTheme = ThemeModes.Normalize(c.Theme);
        _savedBackupDirectory = c.BackupDirectory ?? "";
        _savedDateFormat = DisplaySettings.ParseDateFormat(c.DateFormat);
        _savedCompactTiles = c.CompactTiles;
        _savedShowPreviews = c.ShowPreviews;
        _savedAutoBackup = c.AutoBackupNewInstances;
        _savedBlockWhileRunning = c.BlockWhileRunning;
        _savedHeaderScenery = c.ShowHeaderScenery;
        _savedBackupCheck = Enum.TryParse<BackupCheckMode>(c.BackupCheck, true, out var check) ? check : BackupCheckMode.All;
        _savedLogKeepDays = LogKeepChoices.Any(k => k.Days == c.LogKeepDays) ? c.LogKeepDays : Log.DefaultKeepDays;
        _savedNewSaveBackup = Enum.TryParse<NewSaveBackupMode>(c.AutoBackupNewSaves, true, out var newSaves) ? newSaves : NewSaveBackupMode.ManualSaves;

        SelectedTheme = ThemeChoices.First(t => t.Mode == _savedTheme);
        BackupDirectory = _savedBackupDirectory;
        SelectedDateFormat = DateChoices.First(d => d.Mode == _savedDateFormat);
        CompactTiles = _savedCompactTiles;
        ShowPreviews = _savedShowPreviews;
        AutoBackupNewInstances = _savedAutoBackup;
        BlockWhileRunning = _savedBlockWhileRunning;
        ShowHeaderScenery = _savedHeaderScenery;
        SelectedBackupCheck = BackupCheckChoices.First(b => b.Mode == _savedBackupCheck);
        SelectedLogKeep = LogKeepChoices.First(k => k.Days == _savedLogKeepDays);
        SelectedNewSaveBackup = NewSaveBackupChoices.First(n => n.Mode == _savedNewSaveBackup);
        OnPropertyChanged(nameof(HasChanges));
        SaveCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Asks the window to close (after saving or discarding).</summary>
    public event Action? CloseRequested;

    public IReadOnlyList<ThemeChoice> Themes => ThemeChoices;
    public IReadOnlyList<DateChoice> DateFormats => DateChoices;
    public IReadOnlyList<BackupCheckChoice> BackupChecks => BackupCheckChoices;
    public IReadOnlyList<LogKeepChoice> LogKeeps => LogKeepChoices;
    public IReadOnlyList<NewSaveBackupChoice> NewSaveBackups => NewSaveBackupChoices;
    public bool HasLogFolder => Log.Directory is not null;
    public string DefaultBackupDirectory => AppPaths.DefaultBackupDirectory;

    /// <summary>True once settings were saved.</summary>
    public bool Saved { get; private set; }

    /// <summary>True when backups were deleted (the main window refreshes its backup info).</summary>
    public bool BackupsDeleted { get; private set; }

    /// <summary>True when "Reset all settings" was used (the main window reloads filter, sort and theme).</summary>
    public bool SettingsReset { get; private set; }

    /// <summary>Short summary for the main window's status bar.</summary>
    public string? Summary { get; private set; }

    // ---- Draft settings ----

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasChanges))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial ThemeChoice SelectedTheme { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasChanges))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial DateChoice SelectedDateFormat { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasChanges))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool ShowHeaderScenery { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasChanges))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool CompactTiles { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasChanges))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool ShowPreviews { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasChanges))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool AutoBackupNewInstances { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasChanges))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool BlockWhileRunning { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasChanges), nameof(IsCheckOff), nameof(IsCheckNewest), nameof(IsCheckAll), nameof(BackupCheckChipText), nameof(BackupCheckChipTooltip))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial BackupCheckChoice SelectedBackupCheck { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasChanges))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial LogKeepChoice SelectedLogKeep { get; set; }

    /// <summary>"Back up new saves": when the game saves a slot, the slot is backed up (all, only autosaves or only manual saves).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasChanges))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial NewSaveBackupChoice SelectedNewSaveBackup { get; set; }

    // The automatic check is chosen in the drop-down part of the "Check now" button; a chip shows the choice.
    public bool IsCheckOff => SelectedBackupCheck.Mode == BackupCheckMode.Off;
    public bool IsCheckNewest => SelectedBackupCheck.Mode == BackupCheckMode.Newest;
    public bool IsCheckAll => SelectedBackupCheck.Mode == BackupCheckMode.All;

    public string BackupCheckChipText => SelectedBackupCheck.Mode switch
    {
        BackupCheckMode.Off => "At start: off",
        BackupCheckMode.Newest => "At start: newest",
        _ => "At start: all",
    };

    public string BackupCheckChipTooltip => SelectedBackupCheck.Mode switch
    {
        BackupCheckMode.Off => "Backups are not checked automatically",
        BackupCheckMode.Newest => "The newest backup of each instance is checked at every start",
        _ => "All backups are checked at every start",
    };

    [RelayCommand]
    private void SetBackupCheck(BackupCheckMode mode) => SelectedBackupCheck = BackupChecks.First(c => c.Mode == mode);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasChanges), nameof(IsBackupDirectoryChanged), nameof(ShowCopyHint))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(CopyBackupsCommand))]
    public partial string BackupDirectory { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(CopyBackupsCommand))]
    public partial string BackupDirectoryError { get; set; } = "";

    /// <summary>The hint with "Copy them over" – only when the folder changes and there is something to copy.</summary>
    public bool ShowCopyHint => IsBackupDirectoryChanged && HasBackups;

    /// <summary>The draft as it would be stored: null = default location.</summary>
    private string? NormalizedBackupDirectory
    {
        get
        {
            var expanded = PlatformPaths.ExpandUserPath(BackupDirectory);
            if (expanded.Length == 0 || !Path.IsPathFullyQualified(expanded))
                return null;
            var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(expanded));
            return PathUtil.PathsEqual(full, AppPaths.DefaultBackupDirectory) ? null : full;
        }
    }

    public bool IsBackupDirectoryChanged =>
        !PathUtil.PathsEqual(NormalizedBackupDirectory, _savedBackupDirectory);

    public bool HasChanges =>
        SelectedTheme.Mode != _savedTheme || SelectedDateFormat.Mode != _savedDateFormat || ShowHeaderScenery != _savedHeaderScenery
        || CompactTiles != _savedCompactTiles || ShowPreviews != _savedShowPreviews
        || AutoBackupNewInstances != _savedAutoBackup || BlockWhileRunning != _savedBlockWhileRunning
        || SelectedBackupCheck.Mode != _savedBackupCheck || SelectedLogKeep.Days != _savedLogKeepDays || SelectedNewSaveBackup.Mode != _savedNewSaveBackup || IsBackupDirectoryChanged;

    private void ValidateBackupDirectory()
    {
        var expanded = PlatformPaths.ExpandUserPath(BackupDirectory);
        BackupDirectoryError = expanded.Length == 0 ? ""
            : !Path.IsPathFullyQualified(expanded) ? "Please enter a full path, e.g. D:\\Backups\\Kokiri."
            : File.Exists(expanded) ? "This is a file, not a folder."
            : "";
    }

    [RelayCommand]
    private async Task BrowseBackupDirectoryAsync()
    {
        var current = PlatformPaths.ExpandUserPath(BackupDirectory);
        var start = Directory.Exists(current) ? current : Directory.Exists(_backups.BackupRoot) ? _backups.BackupRoot : null;
        var path = await _dialogs.PickFolderAsync("Select the folder for backups", start);
        if (path is not null)
            BackupDirectory = path;
    }

    [RelayCommand]
    private void ResetBackupDirectory() => BackupDirectory = "";

    private bool CanSave() => HasChanges && BackupDirectoryError.Length == 0;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        var c = _config.Config;
        c.Theme = SelectedTheme.Mode;
        c.DateFormat = SelectedDateFormat.Mode.ToString();
        c.ShowHeaderScenery = ShowHeaderScenery;
        c.CompactTiles = CompactTiles;
        c.ShowPreviews = ShowPreviews;
        c.AutoBackupNewInstances = AutoBackupNewInstances;
        c.BlockWhileRunning = BlockWhileRunning;
        c.BackupCheck = SelectedBackupCheck.Mode.ToString();
        c.BackupDirectory = NormalizedBackupDirectory;
        c.LogKeepDays = SelectedLogKeep.Days;
        c.AutoBackupNewSaves = SelectedNewSaveBackup.Mode.ToString();
        await _config.SaveAsync();
        Log.DeleteOldFiles(c.LogKeepDays);
        _theme.Apply(SelectedTheme.Mode);
        DisplaySettings.Current.Load(c);

        Saved = true;
        Summary = "Settings saved.";
        Log.Info("Settings", $"Saved - theme {SelectedTheme.Mode}, dates {SelectedDateFormat.Mode}, header scenery {OnOff(ShowHeaderScenery)}, " +
                             $"compact cards {OnOff(CompactTiles)} (previews {OnOff(ShowPreviews)}), auto backup of new instances {OnOff(AutoBackupNewInstances)}, back up new saves {SelectedNewSaveBackup.Mode}, " +
                             $"block while running {OnOff(BlockWhileRunning)}, backup check {SelectedBackupCheck.Mode}, keep logs {SelectedLogKeep.Label.ToLowerInvariant()}, backup folder {c.BackupDirectory ?? "default (" + AppPaths.DefaultBackupDirectory + ")"}");
        TakeOverSaved();
        CloseRequested?.Invoke();
    }

    private static string OnOff(bool value) => value ? "on" : "off";

    [RelayCommand]
    private async Task CancelAsync()
    {
        if (HasChanges && !await _dialogs.ConfirmAsync("Discard changes",
                "You have unsaved changes. Close the settings without saving them?", "Discard"))
            return;
        CloseRequested?.Invoke();
    }

    // ---- Header buttons ----

    [RelayCommand]
    private Task OpenConfigFolderAsync() => _dialogs.OpenFolderAsync(AppPaths.ConfigDirectory);

    [RelayCommand]
    private async Task OpenLogFolderAsync()
    {
        if (Log.Directory is { } directory)
            await _dialogs.OpenFolderAsync(directory);
    }

    // ---- Backups ----

    /// <summary>E.g. "4 backups of 2 instances · 1.2 MB" – shown in the danger zone.</summary>
    [ObservableProperty]
    public partial string BackupSummary { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowCopyHint))]
    [NotifyCanExecuteChangedFor(nameof(CopyBackupsCommand), nameof(CheckBackupsCommand))]
    public partial bool HasBackups { get; set; }

    private void RefreshBackupSummary()
    {
        var all = _backups.ListAllBackups();
        HasBackups = all.Count > 0;
        BackupSummary = DangerPrompts.Summarize(all);
    }

    // ---- Check backups ----

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckBackupsCommand))]
    [NotifyPropertyChangedFor(nameof(CheckOk), nameof(CheckWarning))]
    public partial bool IsChecking { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCheckResult), nameof(CheckOk), nameof(CheckWarning))]
    public partial string CheckResultText { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CheckOk), nameof(CheckWarning))]
    public partial bool CheckFoundProblems { get; set; }

    public bool HasCheckResult => CheckResultText.Length > 0;

    // Result icons: a check mark when done without problems, a warning sign otherwise; none while it runs.
    public bool CheckOk => HasCheckResult && !IsChecking && !CheckFoundProblems;
    public bool CheckWarning => HasCheckResult && !IsChecking && CheckFoundProblems;

    private bool CanCheckBackups() => HasBackups && !IsChecking;

    /// <summary>Checks every backup against its checksums now (an action, independent of Save).</summary>
    [RelayCommand(CanExecute = nameof(CanCheckBackups))]
    private async Task CheckBackupsAsync()
    {
        IsChecking = true;
        CheckResultText = "Checking …";
        CheckFoundProblems = false;
        try
        {
            var result = await Task.Run(() => _backups.VerifyAsync(_backups.ListAllBackups()));
            CheckFoundProblems = !result.AllIntact;
            CheckResultText = result.AllIntact
                ? $"All {result.Checked} backup(s) are intact."
                : $"{result.Damaged.Count} of {result.Checked} backup(s) are damaged – see the log.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            CheckFoundProblems = true;
            CheckResultText = $"The check failed: {ex.Message}";
        }
        finally
        {
            IsChecking = false;
        }
        _ = HideCheckResultLaterAsync(CheckResultText, CheckFoundProblems ? ProblemResultTime : OkResultTime);
    }

    /// <summary>How long the result of "Check now" stays visible; problems a little longer (they are in the log, too).</summary>
    public static TimeSpan OkResultTime { get; set; } = TimeSpan.FromSeconds(4);
    public static TimeSpan ProblemResultTime { get; set; } = TimeSpan.FromSeconds(8);

    /// <summary>Removes the result line after a moment – unless a newer check replaced it meanwhile.</summary>
    private async Task HideCheckResultLaterAsync(string shown, TimeSpan after)
    {
        await Task.Delay(after);
        if (!IsChecking && CheckResultText == shown)
            CheckResultText = "";
    }

    // ---- Copy backups to a new folder ----

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CopyBackupsCommand))]
    [NotifyPropertyChangedFor(nameof(CopyOk), nameof(CopyWarning))]
    public partial bool IsCopying { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCopyResult), nameof(CopyOk), nameof(CopyWarning))]
    public partial string CopyResultText { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CopyOk), nameof(CopyWarning))]
    public partial bool CopyFoundProblems { get; set; }

    public bool HasCopyResult => CopyResultText.Length > 0;
    public bool CopyOk => HasCopyResult && !IsCopying && !CopyFoundProblems;
    public bool CopyWarning => HasCopyResult && !IsCopying && CopyFoundProblems;

    private bool CanCopyBackups() => HasBackups && IsBackupDirectoryChanged && BackupDirectoryError.Length == 0 && !IsCopying;

    /// <summary>Copies all existing backups into the newly entered folder (right away; the old ones are kept).</summary>
    [RelayCommand(CanExecute = nameof(CanCopyBackups))]
    private async Task CopyBackupsAsync()
    {
        var target = NormalizedBackupDirectory ?? AppPaths.DefaultBackupDirectory;
        var all = _backups.ListAllBackups();
        if (!await _dialogs.ConfirmAsync("Copy backups",
                $"Copy {DangerPrompts.Summarize(all)} to the new folder?\n\n{PathText.NoBreak(target)}\n\nThe backups in the old folder are kept.",
                "Copy"))
            return;

        IsCopying = true;
        CopyFoundProblems = false;
        CopyResultText = "Copying …";
        try
        {
            var result = await Task.Run(() => _backups.CopyAllBackupsToAsync(target));
            CopyFoundProblems = result.Errors.Count > 0;
            CopyResultText = $"{result.Copied} backup(s) copied" + (result.Skipped > 0 ? $", {result.Skipped} already there" : "") +
                             (result.Errors.Count > 0 ? $", {result.Errors.Count} failed – see the log." : ".");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            CopyFoundProblems = true;
            CopyResultText = $"Copying failed: {ex.Message}";
        }
        finally
        {
            IsCopying = false;
        }
    }

    partial void OnBackupDirectoryChanged(string value)
    {
        ValidateBackupDirectory();
        CopyResultText = "";
        CopyFoundProblems = false;
    }

    [RelayCommand]
    private Task ExportBackupAsync() =>
        _dialogs.ShowExportBackupAsync(new ExportBackupViewModel(_backups, _dialogs, _config.Config.Instances));

    // ---- Danger zone ----

    [RelayCommand]
    private async Task DeleteBackupsAsync()
    {
        var vm = new DeleteBackupsViewModel(_backups, _dialogs, _config.Config.Instances);
        await _dialogs.ShowDeleteBackupsAsync(vm);
        if (vm.BackupsDeleted)
        {
            BackupsDeleted = true;
            Summary = vm.Summary;
        }
        RefreshBackupSummary();
    }

    /// <summary>Every setting back to its default. Instances and backups are kept.</summary>
    [RelayCommand]
    private async Task ResetAllSettingsAsync()
    {
        var customFolder = _config.Config.BackupDirectory is { } folder
            ? $"\n\nThe backup folder goes back to the default; the backups in {PathText.NoBreak(folder)} stay there."
            : "";
        if (!await _dialogs.ConfirmTwiceAsync("Reset all settings",
                "Reset all settings to their defaults?\n\nYour instances and backups are kept." + customFolder,
                "All settings will be reset. This cannot be undone.",
                verb: "Reset", secondTitle: "Confirm reset", secondVerb: "Reset settings"))
            return;

        _config.ResetSettings();
        await _config.SaveAsync();
        _theme.Apply(_config.Config.Theme);
        DisplaySettings.Current.Load(_config.Config);
        TakeOverSaved();
        RefreshBackupSummary();
        SettingsReset = true;
        Summary = "All settings were reset to their defaults.";
        Log.Warning("Settings", "All settings were reset to their defaults (instances and backups were kept).");
    }
}
