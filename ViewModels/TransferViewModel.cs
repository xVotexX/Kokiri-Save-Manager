using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Kokiri_Save_Manager.Core.Logging;
using Kokiri_Save_Manager.Core.Models;
using Kokiri_Save_Manager.Core.Saves;
using Kokiri_Save_Manager.Core.Services;
using Kokiri_Save_Manager.Services;

namespace Kokiri_Save_Manager.ViewModels;

/// <summary>
/// Transfer window: pick a source and a target instance, then check the source slots to transfer.
/// Each checked slot replaces the target slot with the same id.
/// </summary>
public partial class TransferViewModel : SlotCopyViewModel
{
    private static readonly SlotCopyTexts TransferTexts = new(
        SourceLabel: "source",
        MissingSelection: "Please select a source and a target instance.",
        NothingChecked: "Check the slots you want to transfer.",
        SourceEmptySuffix: "nothing to transfer",
        ConfirmTitle: "Confirm transfer",
        Verb: "Transfer",
        Progress: "Transferring saves",
        CompletedTitle: "Transfer complete",
        FailedTitle: "Transfer failed");

    private Guid? _loadedSourceId;
    private int _loadVersion;
    private bool _swapping;

    public TransferViewModel(IDialogService dialogs, TransferService transfers, InstanceInspector inspector,
        BackupService backups, IReadOnlyList<GameInstance> instances, GameInstance? preselectedSource = null)
        : base(dialogs, transfers, inspector, backups)
    {
        Instances = instances;
        SyncOptions(SourceOptions, null);
        SyncOptions(TargetOptions, null);
        Source = preselectedSource ?? instances.FirstOrDefault();
        Target = instances.FirstOrDefault(i => i != Source);
    }

    protected override SlotCopyTexts Texts => TransferTexts;

    public IReadOnlyList<GameInstance> Instances { get; }

    /// <summary>Choices for the source: every instance except the current target (and vice versa).</summary>
    public ObservableCollection<GameInstance> SourceOptions { get; } = [];
    public ObservableCollection<GameInstance> TargetOptions { get; } = [];

    [ObservableProperty]
    public partial GameInstance? Source { get; set; }

    [ObservableProperty]
    public partial GameInstance? Target { get; set; }

    /// <summary>Short description of the chosen instances, e.g. "4 slots · last saved 11.11.2026 23:12:59".</summary>
    [ObservableProperty]
    public partial string SourceSummary { get; set; } = "";

    [ObservableProperty]
    public partial string TargetSummary { get; set; } = "";

    partial void OnSourceChanged(GameInstance? value)
    {
        if (!_swapping)
            SyncOptions(TargetOptions, value);
        _ = LoadAsync();
    }

    partial void OnTargetChanged(GameInstance? value)
    {
        if (!_swapping)
            SyncOptions(SourceOptions, value);
        _ = LoadAsync();
    }

    /// <summary>Exchanges source and target (the only way to reverse the direction when there are just two instances).</summary>
    [RelayCommand]
    private void Swap()
    {
        if (Source is null || Target is null)
            return;
        _swapping = true;
        // Both lists temporarily contain everything, so the new selection is always valid.
        SyncOptions(SourceOptions, null);
        SyncOptions(TargetOptions, null);
        (Source, Target) = (Target, Source);
        _swapping = false;
        SyncOptions(SourceOptions, Target);
        SyncOptions(TargetOptions, Source);
    }

    /// <summary>
    /// Makes <paramref name="options"/> equal to all instances except <paramref name="excluded"/>, changing only what is
    /// necessary so the ComboBox keeps its current selection.
    /// </summary>
    private void SyncOptions(ObservableCollection<GameInstance> options, GameInstance? excluded)
    {
        var desired = Instances.Where(i => i != excluded).ToList();
        for (var i = options.Count - 1; i >= 0; i--)
        {
            if (!desired.Contains(options[i]))
                options.RemoveAt(i);
        }
        for (var i = 0; i < desired.Count; i++)
        {
            if (i >= options.Count || options[i] != desired[i])
                options.Insert(i, desired[i]);
        }
    }

    protected override Task ReloadAsync() => LoadAsync();

    private async Task LoadAsync()
    {
        var version = ++_loadVersion;
        var source = Source;
        var target = Target;
        HasBoth = false;
        RunCommand.NotifyCanExecuteChanged();

        try
        {
            // Read both instances and decode the thumbnails off the UI thread.
            var (sourceLoaded, targetLoaded) = await Task.Run(() => (Load(source), Load(target)));
            if (version != _loadVersion)
                return; // A newer selection was made in the meantime.

            var checkedIds = source is not null && source.Id == _loadedSourceId ? CheckedSlotIds() : [];
            SourceSnapshot = sourceLoaded?.Snapshot;
            TargetSnapshot = targetLoaded?.Snapshot;
            _loadedSourceId = source?.Id;
            RebuildRows(sourceLoaded?.Slots, targetLoaded?.Slots, checkedIds);
            SourceSummary = Describe(SourceSnapshot, sourceLoaded?.Slots);
            TargetSummary = Describe(TargetSnapshot, targetLoaded?.Slots);
        }
        catch (Exception ex)
        {
            if (version != _loadVersion)
                return;
            ErrorText = "Could not read the instances: " + ex.Message;
            Log.Error("Transfer", "Could not read the slots", ex);
        }
    }

    private (InstanceSnapshot Snapshot, List<SlotItemViewModel> Slots)? Load(GameInstance? instance)
    {
        if (instance is null)
            return null;
        var snapshot = Inspector.Inspect(instance);
        return (snapshot, snapshot.Slots.Select(s => new SlotItemViewModel(s)).ToList());
    }

    protected override string DescribeDirection(TransferPlan plan) => $"From: {plan.Source.Name}\nTo:   {plan.Target.Name}";

    protected override string BackupFirstText(TransferPlan plan) => "A backup of both instances will be created first.";

    protected override IEnumerable<GameInstance> InstancesToBackUp(TransferPlan plan) => [plan.Source, plan.Target];

    protected override string BackupReason => BackupService.Reasons.BeforeTransfer;

    protected override string CopiedText(TransferPlan plan, int slotCount) =>
        $"{slotCount} slot(s) were transferred from \"{plan.Source.Name}\" to \"{plan.Target.Name}\" and verified.";

    /// <summary>The next transfer starts with nothing checked.</summary>
    protected override void OnCompleted() => _loadedSourceId = null;
}
