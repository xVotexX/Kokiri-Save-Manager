using System.Globalization;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Kokiri_Save_Manager.Core.IO;
using Kokiri_Save_Manager.Core.Models;
using Kokiri_Save_Manager.Core.Saves;
using Kokiri_Save_Manager.Core.Services;
using Kokiri_Save_Manager.Services;

namespace Kokiri_Save_Manager.ViewModels;

/// <summary>A selectable tag tile in the instance dialog.</summary>
public sealed record TagOption(InstanceTag Tag, string Label, string Description);

/// <summary>One slot found in the chosen saves folder (dialog preview).</summary>
public sealed record SavePreviewSlot(string Id, string Detail, bool IsComplete);

/// <summary>
/// Dialog for adding/editing an instance: a tag (Emulator, Recompile or a custom one), a name,
/// the folder with the save files and optionally the executable (its icon becomes the instance's picture).
/// </summary>
public partial class InstanceEditorViewModel : ViewModelBase
{
    private readonly IDialogService _dialogs;
    private readonly SaveFileLocator _locator;
    private readonly SlotReader _slotReader = new();
    private readonly GameInstance? _existing;
    private readonly IReadOnlyList<GameInstance> _otherInstances;
    private readonly (InstanceTag Tag, string CustomTag, string Name, string SavesPath, string ExePath) _initial;
    private bool _nameAutoFilled;
    private bool _settingName;

    public static IReadOnlyList<TagOption> TagOptions { get; } =
    [
        new(InstanceTag.Emulator, "Emulator", "e.g. Lichii, Fritchii"),
        new(InstanceTag.Recompile, "Recompile", "e.g. Hookshot, Triforce"),
        new(InstanceTag.Custom, "Custom", "Your own tag"),
    ];

    public InstanceEditorViewModel(IDialogService dialogs, SaveFileLocator locator,
        IReadOnlyList<GameInstance> allInstances, GameInstance? existing = null)
    {
        _dialogs = dialogs;
        _locator = locator;
        _existing = existing;
        _otherInstances = allInstances.Where(i => i.Id != existing?.Id).ToList();
        _initial = (existing?.Tag ?? InstanceTag.Emulator, existing?.CustomTag ?? "", existing?.Name ?? "",
            existing?.SavesPath ?? "", existing?.ExePath ?? "");

        SelectedTag = TagOptions.First(o => o.Tag == (existing?.Tag ?? InstanceTag.Emulator));
        CustomTag = existing?.CustomTag ?? "";
        Name = existing?.Name ?? "";
        SavesPath = existing?.SavesPath ?? "";
        ExePath = existing?.ExePath ?? "";
        Validate();
    }

    public event Action<GameInstance?>? CloseRequested;

    public string Title => _existing is null ? "Add instance" : "Edit instance";
    public bool IsNew => _existing is null;

    /// <summary>Something differs from the saved instance (or, for a new one, anything was entered).</summary>
    public bool HasChanges =>
        SelectedTag.Tag != _initial.Tag
        || (IsCustomTag && (CustomTag ?? "").Trim() != _initial.CustomTag.Trim())
        || (Name ?? "").Trim() != _initial.Name.Trim()
        || (SavesPath ?? "").Trim() != _initial.SavesPath.Trim()
        || (ExePath ?? "").Trim() != _initial.ExePath.Trim();
    public IReadOnlyList<TagOption> Tags => TagOptions;
    public string NameExample => "e.g. Triforce Main / Lichii / Lichii Test Build / ...";
    public string SavesPathExample => PlatformPaths.SavesPathExample;
    public string ExePathExample => PlatformPaths.ExePathExample;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCustomTag))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial TagOption SelectedTag { get; set; }

    public bool IsCustomTag => SelectedTag.Tag == InstanceTag.Custom;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string CustomTag { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string Name { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string SavesPath { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string ExePath { get; set; }

    /// <summary>Icon of the chosen executable; the controller symbol is shown when there is none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasExeIcon))]
    public partial Bitmap? ExeIcon { get; set; }

    public bool HasExeIcon => ExeIcon is not null;

    [ObservableProperty] public partial string TagError { get; set; } = "";
    [ObservableProperty] public partial string NameError { get; set; } = "";
    [ObservableProperty] public partial string PathError { get; set; } = "";
    [ObservableProperty] public partial string ExeError { get; set; } = "";

    // ---- Preview of the saves folder ----
    [ObservableProperty] public partial bool HasPreview { get; set; }
    [ObservableProperty] public partial string PreviewTitle { get; set; } = "";
    [ObservableProperty] public partial string PreviewFolder { get; set; } = "";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPreviewSlots))]
    public partial IReadOnlyList<SavePreviewSlot> PreviewSlots { get; set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPreviewFiles))]
    public partial IReadOnlyList<string> PreviewFiles { get; set; } = [];

    public bool HasPreviewSlots => PreviewSlots.Count > 0;
    public bool HasPreviewFiles => PreviewFiles.Count > 0;
    [ObservableProperty] public partial string PreviewHint { get; set; } = "";

    partial void OnSelectedTagChanged(TagOption value) => Validate();
    partial void OnCustomTagChanged(string value) => Validate();

    partial void OnNameChanged(string value)
    {
        if (!_settingName)
            _nameAutoFilled = false;
        Validate();
    }

    partial void OnSavesPathChanged(string value)
    {
        UpdatePreview();
        Validate();
    }

    partial void OnExePathChanged(string value)
    {
        var path = PlatformPaths.ExpandUserPath(value);
        ExeIcon = File.Exists(path) ? ExeIconLoader.Load(path) : null;

        // Suggest the program's name as instance name while the user has not typed one.
        if (File.Exists(path) && (string.IsNullOrWhiteSpace(Name) || _nameAutoFilled))
        {
            _settingName = true;
            Name = Path.GetFileNameWithoutExtension(path);
            _settingName = false;
            _nameAutoFilled = true;
        }
        Validate();
    }

    private void UpdatePreview()
    {
        var scan = _locator.Scan(SavesPath);
        HasPreview = scan.IsOk;
        if (!scan.IsOk)
            return;

        var slots = SaveFileLocator.GroupSlots(scan.Files);
        PreviewFolder = scan.SaveDirectory!;
        PreviewFiles = SaveFileLocator.GetRootFiles(scan.Files).Select(f => f.RelativePath).ToList();
        PreviewSlots = slots.Select(slot =>
        {
            if (!slot.IsComplete)
                return new SavePreviewSlot(slot.Id, "incomplete – progress.sav or caption.sav is missing", false);
            var (info, _) = _slotReader.Read(slot);
            var details = new[]
            {
                info?.LocationName,
                info?.SavedAt is { } savedAt ? DateDisplay.Format(savedAt) : null,
                info?.IsAutoSave == true ? "Autosave" : null,
            }.Where(s => !string.IsNullOrEmpty(s));
            return new SavePreviewSlot(slot.Id, string.Join("  ·  ", details), true);
        }).ToList();

        PreviewTitle = slots.Count switch
        {
            0 when scan.Files.Count == 0 => "No save files found",
            0 => "No slots found",
            1 => "1 slot found",
            var n => $"{n} slots found",
        };
        PreviewHint = slots.Count == 0
            ? "This folder should directly contain account.sav, option.sav and the slot_XX folders. " +
              "A new installation may not have saves yet – you can still add the instance."
            : "";
    }

    private void Validate()
    {
        OnPropertyChanged(nameof(HasChanges));
        TagError = IsCustomTag && string.IsNullOrWhiteSpace(CustomTag) ? "Please enter a name for your tag." : "";

        var name = Name?.Trim() ?? "";
        NameError = name.Length > 0 && _otherInstances.Any(i => string.Equals(i.Name.Trim(), name, StringComparison.OrdinalIgnoreCase))
            ? "An instance with this name already exists."
            : "";

        var saves = PlatformPaths.ExpandUserPath(SavesPath);
        var conflict = saves.Length > 0 && Directory.Exists(saves)
            ? _otherInstances.FirstOrDefault(i => PathUtil.PathsEqual(PlatformPaths.ExpandUserPath(i.SavesPath), saves))
            : null;
        PathError = saves.Length == 0 ? ""
            : !Directory.Exists(saves) ? "This folder does not exist."
            : conflict is not null ? $"This saves folder is already used by \"{conflict.Name}\"."
            : "";

        var exe = PlatformPaths.ExpandUserPath(ExePath);
        ExeError = exe.Length > 0 && !PlatformPaths.ExecutableExists(exe) ? "This program does not exist." : "";
    }

    [RelayCommand]
    private async Task BrowseSavesAsync()
    {
        var start = Directory.Exists(PlatformPaths.ExpandUserPath(SavesPath)) ? PlatformPaths.ExpandUserPath(SavesPath) : null;
        var path = await _dialogs.PickFolderAsync("Select the folder with the save files", start);
        if (path is not null)
            SavesPath = path;
    }

    [RelayCommand]
    private async Task BrowseExeAsync()
    {
        var current = PlatformPaths.ExpandUserPath(ExePath);
        var start = File.Exists(current) ? Path.GetDirectoryName(current) : null;
        var path = await _dialogs.PickFileAsync("Select the emulator or recompile executable", start);
        if (path is not null)
            ExePath = path;
    }

    [RelayCommand]
    private void ClearExe() => ExePath = "";

    private bool CanSave() =>
        !string.IsNullOrWhiteSpace(Name) && Directory.Exists(PlatformPaths.ExpandUserPath(SavesPath))
        && TagError.Length == 0 && NameError.Length == 0 && PathError.Length == 0 && ExeError.Length == 0;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save()
    {
        var exe = PlatformPaths.ExpandUserPath(ExePath);
        var instance = (_existing ?? new GameInstance { Name = "", SavesPath = "" }) with
        {
            Name = Name.Trim(),
            Tag = SelectedTag.Tag,
            CustomTag = IsCustomTag ? CustomTag.Trim() : null,
            SavesPath = PathUtil.Normalize(PlatformPaths.ExpandUserPath(SavesPath)),
            ExePath = exe.Length == 0 ? null : Path.GetFullPath(exe),
        };
        CloseRequested?.Invoke(instance);
    }

    [RelayCommand]
    private void Cancel() => CloseRequested?.Invoke(null);


}
