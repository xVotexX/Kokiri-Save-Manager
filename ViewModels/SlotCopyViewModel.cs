using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Kokiri_Save_Manager.Core.IO;
using Kokiri_Save_Manager.Core.Models;
using Kokiri_Save_Manager.Core.Saves;
using Kokiri_Save_Manager.Core.Services;
using Kokiri_Save_Manager.Services;

namespace Kokiri_Save_Manager.ViewModels;

/// <summary>
/// One line of a slot comparison: the source slot (checkable) on the left and the target slot with the
/// same id on the right, which illustrates what would be overwritten (or removed).
/// </summary>
public partial class TransferSlotRowViewModel : ViewModelBase
{
    public TransferSlotRowViewModel(string slotId, SlotItemViewModel? source, SlotItemViewModel? target, string sourceEmptyText)
    {
        SlotId = slotId;
        SourceSlot = source;
        TargetSlot = target;
        SourceEmptyText = sourceEmptyText;
        if (source is not null)
            source.PropertyChanged += OnSourcePropertyChanged;
    }

    public string SlotId { get; }
    public SlotItemViewModel? SourceSlot { get; }
    public SlotItemViewModel? TargetSlot { get; }

    /// <summary>Shown when the source has no such slot, e.g. "slot_02 – nothing to transfer".</summary>
    public string SourceEmptyText { get; }

    public string TargetEmptyText => $"{SlotId} – empty";

    /// <summary>Only complete source slots can be copied.</summary>
    public bool CanSelect => SourceSlot is { IsComplete: true };

    public bool IsSelected => SourceSlot?.IsChecked == true;

    /// <summary>The target slot is deleted ("remove slots missing in the source").</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAffected))]
    public partial bool IsRemoval { get; set; }

    /// <summary>The target slot changes: overwritten by the checked source slot or removed.</summary>
    public bool IsAffected => IsSelected || IsRemoval;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAction))]
    public partial string ActionText { get; set; } = "";

    public bool HasAction => ActionText.Length > 0;

    [ObservableProperty]
    public partial bool ActionIsWarning { get; set; }

    public event Action? SelectionChanged;

    /// <summary>A click on the source card toggles the slot (like the tiles in the main window).</summary>
    public void ToggleSource()
    {
        if (CanSelect)
            SourceSlot!.IsChecked = !SourceSlot.IsChecked;
    }

    private void OnSourcePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SlotItemViewModel.IsChecked))
            return;
        OnPropertyChanged(nameof(IsSelected));
        OnPropertyChanged(nameof(IsAffected));
        SelectionChanged?.Invoke();
    }
}

/// <summary>Wording that differs between copying from an instance (transfer) and from a backup (restore).</summary>
public sealed record SlotCopyTexts(
    string SourceLabel,          // "source" / "backup" – used inside sentences
    string MissingSelection,     // shown while source or target is missing
    string NothingChecked,       // hint while no slot is checked
    string SourceEmptySuffix,    // "nothing to transfer" / "not in this backup"
    string ConfirmTitle,
    string Verb,                 // confirm button when nothing is overwritten: "Transfer" / "Load"
    string Progress,             // "Transferring saves" / "Loading the backup"
    string CompletedTitle,
    string FailedTitle);

/// <summary>
/// Shared logic of the transfer and the restore window: compare the slots of a source (an instance or a
/// backup) with a target instance, let the user check source slots, plan with <see cref="TransferService"/>,
/// confirm, optionally back up, execute and reload.
/// </summary>
public abstract partial class SlotCopyViewModel : ViewModelBase
{
    protected readonly IDialogService Dialogs;
    protected readonly TransferService Transfers;
    protected readonly InstanceInspector Inspector;
    protected readonly BackupService Backups;

    protected InstanceSnapshot? SourceSnapshot;
    protected InstanceSnapshot? TargetSnapshot;
    private TransferPlan? _plan;
    private bool _suppressRowEvents;

    protected SlotCopyViewModel(IDialogService dialogs, TransferService transfers, InstanceInspector inspector, BackupService backups)
    {
        Dialogs = dialogs;
        Transfers = transfers;
        Inspector = inspector;
        Backups = backups;
    }

    public event Action? CloseRequested;

    /// <summary>True if backups or saves were written (the main window then refreshes).</summary>
    public bool AnythingChanged { get; protected set; }

    public ObservableCollection<TransferSlotRowViewModel> Rows { get; } = [];

    protected abstract SlotCopyTexts Texts { get; }

    /// <summary>Setting "Block while the program is running": a running target is an error, not just a warning.</summary>
    public bool BlockWhenTargetRunning { get; init; } = true;

    /// <summary>The slot list is enabled as soon as source and target are chosen and loaded.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoSlots))]
    public partial bool HasBoth { get; set; }

    [ObservableProperty]
    public partial string SlotsHeader { get; set; } = "Slots";

    [ObservableProperty]
    public partial bool BackupFirst { get; set; } = true;

    /// <summary>account.sav and option.sav hold game-wide settings (e.g. voice language), so they are opt-in.</summary>
    [ObservableProperty]
    public partial bool IncludeGlobalFiles { get; set; }

    /// <summary>Delete target slots the source does not have, so the target ends up with the source's slots.</summary>
    [ObservableProperty]
    public partial bool RemoveMissingSlots { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RunCommand))]
    public partial bool IsBusy { get; set; }

    [ObservableProperty] public partial string ErrorText { get; set; } = "";
    [ObservableProperty] public partial string WarningText { get; set; } = "";
    [ObservableProperty] public partial string InfoText { get; set; } = "";
    [ObservableProperty] public partial string StatusText { get; set; } = "";

    public bool HasNoSlots => HasBoth && Rows.Count == 0;

    /// <summary>"Select all" state over the selectable source slots (<c>null</c> = some).</summary>
    public bool? AllSelected
    {
        get
        {
            var selectable = Rows.Where(r => r.CanSelect).ToList();
            if (selectable.Count == 0 || selectable.All(r => !r.IsSelected))
                return false;
            return selectable.All(r => r.IsSelected) ? true : null;
        }
        set
        {
            var check = value == true;
            _suppressRowEvents = true;
            foreach (var row in Rows.Where(r => r.CanSelect))
                row.SourceSlot!.IsChecked = check;
            _suppressRowEvents = false;
            OnPropertyChanged();
            UpdatePlan();
        }
    }

    partial void OnIncludeGlobalFilesChanged(bool value) => UpdatePlan();
    partial void OnRemoveMissingSlotsChanged(bool value) => UpdatePlan();

    // ---- What the subclasses provide ----

    /// <summary>"From: … / To: …" lines at the top of the confirmation.</summary>
    protected abstract string DescribeDirection(TransferPlan plan);

    /// <summary>Line in the confirmation when <see cref="BackupFirst"/> is on.</summary>
    protected abstract string BackupFirstText(TransferPlan plan);

    protected abstract IEnumerable<GameInstance> InstancesToBackUp(TransferPlan plan);
    protected abstract string BackupReason { get; }

    /// <summary>First line of the success message.</summary>
    protected abstract string CopiedText(TransferPlan plan, int slotCount);

    /// <summary>Reads source and target again (after a run).</summary>
    protected abstract Task ReloadAsync();

    /// <summary>Extra checks of a plan, e.g. damaged backup files. Errors block the run.</summary>
    protected virtual void ValidatePlan(TransferPlan plan, List<string> errors) { }

    /// <summary>Called after a successful run, before reloading.</summary>
    protected virtual void OnCompleted() { }

    // ---- Rows and plan ----

    protected HashSet<string> CheckedSlotIds() =>
        Rows.Where(r => r.IsSelected).Select(r => r.SlotId).ToHashSet(StringComparer.OrdinalIgnoreCase);

    protected void RebuildRows(List<SlotItemViewModel>? source, List<SlotItemViewModel>? target, HashSet<string> checkedIds)
    {
        // Without both sides there is nothing meaningful to show (the list is disabled then).
        if (SourceSnapshot is null || TargetSnapshot is null)
        {
            source = target = null;
            checkedIds = [];
        }

        _suppressRowEvents = true;
        foreach (var old in Rows)
            old.SelectionChanged -= OnRowSelectionChanged;
        Rows.Clear();

        var ids = (source ?? []).Select(s => s.Id).Union((target ?? []).Select(s => s.Id), StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase);
        foreach (var id in ids)
        {
            var src = source?.FirstOrDefault(s => s.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
            var tgt = target?.FirstOrDefault(s => s.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
            if (src is not null)
                src.IsChecked = checkedIds.Contains(id) && src.IsComplete;
            var row = new TransferSlotRowViewModel(id, src, tgt, $"{id} – {Texts.SourceEmptySuffix}");
            row.SelectionChanged += OnRowSelectionChanged;
            Rows.Add(row);
        }
        _suppressRowEvents = false;

        HasBoth = SourceSnapshot is not null && TargetSnapshot is not null;
        OnPropertyChanged(nameof(HasNoSlots));
        OnPropertyChanged(nameof(AllSelected));
        UpdatePlan();
    }

    private void OnRowSelectionChanged()
    {
        if (_suppressRowEvents)
            return;
        OnPropertyChanged(nameof(AllSelected));
        UpdatePlan();
    }

    protected void UpdatePlan()
    {
        _plan = null;
        ErrorText = WarningText = InfoText = "";
        foreach (var row in Rows)
        {
            row.ActionText = "";
            row.ActionIsWarning = false;
            row.IsRemoval = false;
        }

        var selected = Rows.Where(r => r.IsSelected).Select(r => r.SlotId).ToList();
        SlotsHeader = selected.Count == 0 ? "Slots" : $"Slots ({selected.Count} selected)";

        if (SourceSnapshot is null || TargetSnapshot is null)
        {
            ErrorText = Texts.MissingSelection;
            RunCommand.NotifyCanExecuteChanged();
            return;
        }

        var plan = Transfers.CreatePlan(SourceSnapshot, TargetSnapshot, selected, IncludeGlobalFiles, RemoveMissingSlots,
            Texts.SourceLabel, BlockWhenTargetRunning);
        var errors = plan.Errors.ToList();
        if (errors.Count == 0)
            ValidatePlan(plan, errors);
        _plan = errors.Count == 0 ? plan : null;

        foreach (var change in plan.Slots)
        {
            var row = Rows.FirstOrDefault(r => r.SlotId == change.SlotId);
            if (row is null)
                continue;
            row.ActionText = change.Action switch
            {
                TransferAction.Create => "Creates",
                TransferAction.Remove => "Removes",
                _ when change.TargetIsNewer => "⚠ Overwrites a newer save",
                _ => "Overwrites",
            };
            row.ActionIsWarning = change.TargetIsNewer;
            row.IsRemoval = change.Action == TransferAction.Remove;
        }

        ErrorText = string.Join("\n", errors);
        WarningText = string.Join("\n", plan.Warnings);
        InfoText = selected.Count == 0 && plan.Removals.Count == 0 && errors.Count == 0
            ? Texts.NothingChecked
            : string.Join("\n", plan.Infos);
        RunCommand.NotifyCanExecuteChanged();
    }

    private bool CanRun() => !IsBusy && _plan is { CanExecute: true };

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task RunAsync()
    {
        var plan = _plan!;
        var message = new StringBuilder()
            .AppendLine(DescribeDirection(plan))
            .AppendLine()
            .AppendLine($"Target folder: {PathText.NoBreak(plan.TargetSaveDirectory)}")
            .AppendLine()
            .AppendLine("Slots:");
        foreach (var change in plan.Slots)
        {
            var existing = Rows.FirstOrDefault(r => r.SlotId == change.SlotId)?.TargetSlot;
            message.AppendLine(change.Action switch
            {
                TransferAction.Create => $"  • {change.SlotId}: new slot is created",
                TransferAction.Remove => $"  • {change.SlotId}: REMOVED from the target ({existing?.Summary ?? "unreadable"})",
                _ => $"  • {change.SlotId}: OVERWRITES the existing save ({existing?.Summary ?? "unreadable"})",
            });
        }
        if (plan.Slots.Count == 0)
            message.AppendLine("  (none)");
        if (IncludeGlobalFiles)
            message.AppendLine().AppendLine("account.sav and option.sav (game-wide settings) are overwritten as well.");
        message.AppendLine()
            .AppendLine(BackupFirst
                ? BackupFirstText(plan)
                : "⚠ NO backup will be created. Overwritten or removed saves will be lost.");
        if (plan.Warnings.Count > 0)
            message.AppendLine().AppendLine(string.Join("\n", plan.Warnings.Select(w => "⚠ " + w)));

        var removes = plan.Removals.Count > 0;
        var overwrites = plan.Slots.Any(s => s.Action == TransferAction.Overwrite)
                         || plan.Items.Any(i => i.SlotId is null && i.Action == TransferAction.Overwrite);
        var confirmText = removes ? $"{Texts.Verb} and remove" : overwrites ? "Overwrite" : Texts.Verb;
        // Removing slots deletes saves: red button, and Enter does not confirm.
        if (!await Dialogs.ConfirmAsync(Texts.ConfirmTitle, message.ToString(), confirmText, destructive: removes))
            return;

        // The game may have been started while the confirmation was open – check once more right before writing.
        if (BlockWhenTargetRunning && ProcessGuard.IsRunning(plan.Target.ExePath))
        {
            UpdatePlan();
            await Dialogs.ShowMessageAsync(Texts.FailedTitle,
                $"\"{plan.Target.Name}\" was started in the meantime. Close it first – nothing was changed.");
            return;
        }

        IsBusy = true;
        try
        {
            if (BackupFirst)
            {
                foreach (var instance in InstancesToBackUp(plan))
                {
                    StatusText = $"Backing up \"{instance.Name}\" …";
                    var result = await Task.Run(() => Backups.CreateBackupAsync(instance, BackupReason));
                    AnythingChanged |= result.Created;
                }
            }

            StatusText = $"{Texts.Progress} …";
            var count = await Task.Run(() => Transfers.ExecuteAsync(plan));
            AnythingChanged = true;

            var copied = plan.Slots.Count(s => s.Action != TransferAction.Remove);
            var removed = plan.Removals.Count;
            StatusText = removed == 0 ? $"{Texts.CompletedTitle}: {copied} slot(s)." : $"{Texts.CompletedTitle}: {copied} slot(s), {removed} removed.";
            var lines = new List<string>();
            if (copied > 0)
                lines.Add(CopiedText(plan, copied));
            if (removed > 0)
                lines.Add($"{removed} slot(s) were removed from \"{plan.Target.Name}\": {string.Join(", ", plan.Removals.Select(r => r.SlotId))}.");
            if (copied == 0 && removed == 0)
                lines.Add("account.sav and option.sav were replaced.");
            lines.Add($"({count} file(s) changed.)");
            await Dialogs.ShowMessageAsync(Texts.CompletedTitle, string.Join("\n", lines));
            OnCompleted();
        }
        catch (Exception ex)
        {
            StatusText = $"{Texts.FailedTitle}.";
            await Dialogs.ShowMessageAsync(Texts.FailedTitle, ex.Message);
        }
        finally
        {
            IsBusy = false;
            await ReloadAsync();
        }
    }

    [RelayCommand]
    private void Close() => CloseRequested?.Invoke();

    /// <summary>E.g. "4 slots · last saved 11.11.2026 23:12:59".</summary>
    protected static string Describe(InstanceSnapshot? snapshot, List<SlotItemViewModel>? slots)
    {
        if (snapshot is null)
            return "";
        if (!snapshot.Scan.IsOk)
            return snapshot.Scan.StatusMessage;
        var count = slots?.Count ?? 0;
        var text = count == 1 ? "1 slot" : $"{count} slots";
        var latest = slots?.Max(s => s.SavedAt);
        return latest is { } t ? $"{text} · last saved {DateDisplay.Format(t)}" : text;
    }
}
