using Kokiri_Save_Manager.Core.IO;
using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Kokiri_Save_Manager.Core.Logging;
using Kokiri_Save_Manager.Core.Models;
using Kokiri_Save_Manager.Core.Saves;
using Kokiri_Save_Manager.Core.Services;
using Kokiri_Save_Manager.Services;

namespace Kokiri_Save_Manager.ViewModels;

/// <summary>A backup in the "Load from backup" list.</summary>
public sealed class BackupChoice(BackupInfo info, bool isOwn, bool instanceExists)
{
    public BackupInfo Info { get; } = info;
    public string Path => Info.Path;
    public string InstanceName => Info.Manifest.InstanceName;

    /// <summary>The instance's tag at the time of the backup ("Emulator", "Recompile" or a custom one).</summary>
    public string Tag => Info.Manifest.Tag;
    public bool HasTag => !string.IsNullOrWhiteSpace(Tag);
    public string CreatedText => DateDisplay.Format(Info.Manifest.CreatedAt.LocalDateTime);
    public string CreatedExact => DateDisplay.Exact(Info.Manifest.CreatedAt.LocalDateTime);

    /// <summary>Backup of the instance it is loaded into.</summary>
    public bool IsOwn { get; } = isOwn;

    /// <summary>"other instance" / "removed instance" for backups that were not made from the target.</summary>
    public string Badge => IsOwn ? "" : instanceExists ? "other instance" : "removed instance";
    public bool HasBadge => !IsOwn;

    public string Details
    {
        get
        {
            var m = Info.Manifest;
            var slots = m.Slots.Count switch { 0 => "account only", 1 => m.Slots[0], var n => $"{n} slots" };
            return $"{BackupService.Reasons.Describe(m.Reason)}  ·  {slots}  ·  {ByteSize.Format(m.Files.Sum(f => f.Size))}";
        }
    }
}

/// <summary>
/// "Load from backup" window: pick a backup (of any instance) and load all of it or single slots into the
/// instance the window was opened for. Works like the transfer window with the backup as the source.
/// </summary>
public partial class RestoreViewModel : SlotCopyViewModel
{
    private static readonly SlotCopyTexts RestoreTexts = new(
        SourceLabel: "backup",
        MissingSelection: "Please select a backup.",
        NothingChecked: "Check the slots you want to load.",
        SourceEmptySuffix: "not in this backup",
        ConfirmTitle: "Confirm loading the backup",
        Verb: "Load",
        Progress: "Loading the backup",
        CompletedTitle: "Backup loaded",
        FailedTitle: "Loading failed");

    private readonly HashSet<Guid> _knownInstanceIds;
    private IReadOnlySet<string> _damagedFiles = new HashSet<string>();
    private string? _loadedBackupPath;
    private int _loadVersion;

    public RestoreViewModel(IDialogService dialogs, TransferService transfers, InstanceInspector inspector,
        BackupService backups, GameInstance target, IEnumerable<GameInstance> knownInstances)
        : base(dialogs, transfers, inspector, backups)
    {
        Target = target;
        _knownInstanceIds = knownInstances.Select(i => i.Id).ToHashSet();
        ReloadChoices(null);
    }

    protected override SlotCopyTexts Texts => RestoreTexts;

    /// <summary>The instance the backup is loaded into.</summary>
    public GameInstance Target { get; }

    public string BackupFirstLabel => $"Back up \"{Target.Name}\" first (recommended)";
    public string TargetColumnTitle => $"SLOTS OF {Target.Name.ToUpperInvariant()} – replaced by the checked slot";

    /// <summary>
    /// Backups of the target first (newest first), then the other – also removed – instances, each as one block
    /// (blocks ordered by their newest backup, newest first inside a block).
    /// </summary>
    public ObservableCollection<BackupChoice> Choices { get; } = [];

    [ObservableProperty]
    public partial BackupChoice? SelectedBackup { get; set; }

    [ObservableProperty]
    public partial string SourceSummary { get; set; } = "";

    [ObservableProperty]
    public partial string TargetSummary { get; set; } = "";

    /// <summary>The selected backup does not match its checksums (shown as a warning on the backup card).</summary>
    [ObservableProperty]
    public partial bool IsBackupDamaged { get; set; }

    partial void OnSelectedBackupChanged(BackupChoice? value) => _ = LoadAsync();

    private void ReloadChoices(string? keepPath)
    {
        var all = Backups.ListAllBackups()
            .Select(b => new BackupChoice(b, b.Manifest.InstanceId == Target.Id, _knownInstanceIds.Contains(b.Manifest.InstanceId)))
            .GroupBy(c => c.Info.Manifest.InstanceId)
            .OrderByDescending(g => g.First().IsOwn)
            .ThenByDescending(g => g.Max(c => c.Info.Manifest.CreatedAt))
            .SelectMany(g => g.OrderByDescending(c => c.Info.Manifest.CreatedAt))
            .ToList();
        Choices.Clear();
        foreach (var choice in all)
            Choices.Add(choice);
        SelectedBackup = Choices.FirstOrDefault(c => c.Path == keepPath) ?? Choices.FirstOrDefault();
    }

    protected override async Task ReloadAsync()
    {
        // A backup made just now ("before restore") shows up in the list, the selection stays.
        ReloadChoices(SelectedBackup?.Path);
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        var version = ++_loadVersion;
        var choice = SelectedBackup;
        HasBoth = false;
        RunCommand.NotifyCanExecuteChanged();

        try
        {
            var loaded = await Task.Run(() => Load(choice));
            if (version != _loadVersion)
                return; // A newer selection was made in the meantime.

            var checkedIds = choice is not null && choice.Path == _loadedBackupPath ? CheckedSlotIds() : [];
            _damagedFiles = loaded.Damaged;
            IsBackupDamaged = _damagedFiles.Count > 0;
            SourceSnapshot = loaded.Source;
            TargetSnapshot = loaded.Target;
            _loadedBackupPath = choice?.Path;
            RebuildRows(loaded.SourceSlots, loaded.TargetSlots, checkedIds);
            var sourceText = Describe(SourceSnapshot, loaded.SourceSlots);
            SourceSummary = choice is null ? ""
                : IsBackupDamaged ? $"⚠ {_damagedFiles.Count} file(s) damaged or missing · {sourceText}"
                : $"{sourceText} · checksums OK";
            TargetSummary = Describe(TargetSnapshot, loaded.TargetSlots);
        }
        catch (Exception ex)
        {
            if (version != _loadVersion)
                return;
            ErrorText = "Could not read the backup: " + ex.Message;
            Log.Error("Restore", "Could not read the slots", ex);
        }
    }

    private sealed record Loaded(InstanceSnapshot? Source, List<SlotItemViewModel>? SourceSlots, IReadOnlySet<string> Damaged,
        InstanceSnapshot Target, List<SlotItemViewModel> TargetSlots);

    /// <summary>Reads the backup and the target and verifies the backup's checksums (off the UI thread).</summary>
    private async Task<Loaded> Load(BackupChoice? choice)
    {
        var target = Inspector.Inspect(Target);
        var targetSlots = target.Slots.Select(s => new SlotItemViewModel(s)).ToList();
        if (choice is null)
            return new Loaded(null, null, new HashSet<string>(), target, targetSlots);

        // The backup folder has the same layout as a save folder, so it is read like an instance.
        var asInstance = new GameInstance
        {
            Name = $"Backup of {choice.InstanceName} ({choice.CreatedText})",
            SavesPath = choice.Path,
        };
        var source = Inspector.Inspect(asInstance);
        var damaged = await Backups.FindDamagedFilesAsync(choice.Info);
        return new Loaded(source, source.Slots.Select(s => new SlotItemViewModel(s)).ToList(), damaged, target, targetSlots);
    }
    /// <summary>Damaged backup files must never be loaded – only the slots that contain them are blocked.</summary>
    protected override void ValidatePlan(TransferPlan plan, List<string> errors)
    {
        foreach (var item in plan.Items.Where(i => _damagedFiles.Contains(i.Source.RelativePath)))
            errors.Add($"{item.Source.RelativePath} in the backup is damaged or missing (checksum mismatch) and cannot be loaded.");
    }

    protected override string DescribeDirection(TransferPlan plan)
    {
        var backup = SelectedBackup!;
        return $"Backup: {backup.InstanceName}, {backup.CreatedExact} ({BackupService.Reasons.Describe(backup.Info.Manifest.Reason)})\n" +
               $"Into:   {plan.Target.Name}";
    }

    protected override string BackupFirstText(TransferPlan plan) => $"A backup of \"{plan.Target.Name}\" will be created first.";

    protected override IEnumerable<GameInstance> InstancesToBackUp(TransferPlan plan) => [plan.Target];

    protected override string BackupReason => BackupService.Reasons.BeforeRestore;

    protected override string CopiedText(TransferPlan plan, int slotCount) =>
        $"{slotCount} slot(s) were loaded from the backup ({SelectedBackup?.InstanceName}, {SelectedBackup?.CreatedExact}) into \"{plan.Target.Name}\" and verified.";

    /// <summary>After loading, nothing is checked any more.</summary>
    protected override void OnCompleted() => _loadedBackupPath = null;
}
