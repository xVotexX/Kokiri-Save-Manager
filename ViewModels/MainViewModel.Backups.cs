using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Kokiri_Save_Manager.Core;
using Kokiri_Save_Manager.Core.IO;
using Kokiri_Save_Manager.Core.Logging;
using Kokiri_Save_Manager.Core.Models;
using Kokiri_Save_Manager.Core.Services;
using Kokiri_Save_Manager.Services;

namespace Kokiri_Save_Manager.ViewModels;

/// <summary>Main window: backups (buttons, cooldown against repeated clicks) and "Load from backup".</summary>
public partial class MainViewModel
{
    /// <summary>Pause after a backup in which all backup buttons stay disabled, so they cannot be spammed.</summary>
    private static readonly TimeSpan BackupCooldown = TimeSpan.FromSeconds(2);

    /// <summary>Which button started the last backup – that button shows the countdown.</summary>
    private enum BackupTrigger { Card, Selected, All, Slot }

    private BackupTrigger _cooldownTrigger;

    /// <summary>The slot whose context menu started the backup (it shows the countdown).</summary>
    private (InstanceItemViewModel Item, string SlotId)? _cooldownSlot;

    /// <summary>Whole seconds left of the cooldown, for the countdown on the button.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BackupCheckedText), nameof(BackupAllText))]
    public partial int CooldownSecondsLeft { get; set; }

    /// <summary>True for a moment after a backup finished (see <see cref="BackupCooldown"/>).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(BackupCheckedCommand), nameof(BackupAllCommand))]
    [NotifyPropertyChangedFor(nameof(BackupCheckedText), nameof(BackupAllText))]
    public partial bool IsBackupCoolingDown { get; set; }

    /// <summary>No backup is running and the cooldown is over – used by every backup button, including the cards'.</summary>
    public bool CanBackup => !IsBusy && !IsBackupCoolingDown;

    partial void OnIsBusyChanged(bool value) => NotifyCardBackupButtons();
    partial void OnIsBackupCoolingDownChanged(bool value) => NotifyCardBackupButtons();
    partial void OnCooldownSecondsLeftChanged(int value) => _cooldownSlot?.Item.NotifyBackupAvailability();

    /// <summary>No action is running (clearing a slot waits for backups and transfers).</summary>
    public bool IsIdle => !IsBusy;

    private void NotifyCardBackupButtons()
    {
        foreach (var item in Instances)
            item.NotifyBackupAvailability();
    }

    private bool CanBackupChecked() => CanBackup && CheckedBackupJobs().Count > 0;
    private bool CanBackupAll() => CanBackup && Instances.Count > 0;
    private bool CanRunBulk() => !IsBusy && Instances.Count > 0;

    /// <summary>
    /// The checked slots per instance. A checked instance without any slots is backed up completely
    /// (account.sav / option.sav); slots hidden by the filter are never part of the selection.
    /// </summary>
    private List<(InstanceItemViewModel Item, IReadOnlyCollection<string>? SlotIds)> CheckedBackupJobs()
    {
        var jobs = new List<(InstanceItemViewModel Item, IReadOnlyCollection<string>? SlotIds)>();
        foreach (var item in Instances)
        {
            if (!item.HasSlots)
            {
                if (item.IsChecked == true)
                    jobs.Add((item, null));
            }
            else if (item.CheckedSlotIds is { Count: > 0 } ids)
            {
                jobs.Add((item, ids));
            }
        }
        return jobs;
    }

    /// <summary>Backs up the checked slots (checking an instance checks all its visible slots).</summary>
    [RelayCommand(CanExecute = nameof(CanBackupChecked))]
    private Task BackupCheckedAsync() => BackupAsync(CheckedBackupJobs(), trigger: BackupTrigger.Selected);

    [RelayCommand(CanExecute = nameof(CanBackupAll))]
    private Task BackupAllAsync() =>
        BackupAsync(Instances.Select(i => (i, (IReadOnlyCollection<string>?)null)).ToList(), trigger: BackupTrigger.All);

    public Task BackupInstanceAsync(InstanceItemViewModel item) => BackupAsync([(item, null)]);

    /// <param name="automatic">An automatic backup (new instance): not blocked by the button cooldown.</param>
    private async Task BackupAsync(IReadOnlyList<(InstanceItemViewModel Item, IReadOnlyCollection<string>? SlotIds)> jobs,
        string reason = BackupService.Reasons.Manual, bool automatic = false, BackupTrigger trigger = BackupTrigger.Card,
        (InstanceItemViewModel Item, string SlotId)? slot = null)
    {
        if (jobs.Count == 0 || IsBusy || (!automatic && IsBackupCoolingDown))
            return;

        IsBusy = true;
        var created = 0;
        var problems = new List<string>();
        try
        {
            foreach (var (item, slotIds) in jobs)
            {
                StatusMessage = $"Backing up \"{item.Name}\" …";
                try
                {
                    var result = await Task.Run(() => _backups.CreateBackupAsync(item.Instance, reason, slotIds));
                    if (result.Created)
                        created++;
                    else
                        problems.Add($"{item.Name}: {result.Message}");
                }
                catch (Exception ex)
                {
                    problems.Add($"{item.Name}: {ex.Message}");
                }
                await item.RefreshAsync();
            }
        }
        finally
        {
            IsBusy = false;
            _ = CoolDownAsync(trigger, slot);
        }

        StatusMessage = $"{created} of {jobs.Count} backup(s) created.";
        if (problems.Count > 0)
            await _dialogs.ShowMessageAsync("Backup", $"{created} backup(s) created.\n\nProblems:\n" + string.Join("\n", problems));
    }

    /// <summary>Opens "Load from backup" for an instance – if there is any backup at all (of any instance).</summary>
    public async Task LoadFromBackupAsync(InstanceItemViewModel item)
    {
        if (IsBusy)
            return;
        if (_backups.ListAllBackups().Count == 0)
        {
            await _dialogs.ShowMessageAsync("Load from backup",
                "There are no backups yet.\n\nCreate one with the backup button of an instance – then it can be loaded here.");
            return;
        }

        var vm = new RestoreViewModel(_dialogs, _transfers, _inspector, _backups, item.Instance, AllInstances)
        {
            BlockWhenTargetRunning = _config.Config.BlockWhileRunning,
        };
        using var writing = OwnWrites(); // loading a backup writes into the save folder – not a new save of the game
        await _dialogs.ShowRestoreAsync(vm);
        if (vm.AnythingChanged)
            await RefreshAsync();
    }

    /// <summary>Locks all backup buttons for <see cref="BackupCooldown"/> and counts down on the button that was used.</summary>
    private async Task CoolDownAsync(BackupTrigger trigger, (InstanceItemViewModel Item, string SlotId)? slot = null)
    {
        _cooldownTrigger = trigger;
        _cooldownSlot = slot;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        CooldownSecondsLeft = (int)Math.Ceiling(BackupCooldown.TotalSeconds);
        IsBackupCoolingDown = true;
        while (watch.Elapsed < BackupCooldown)
        {
            CooldownSecondsLeft = (int)Math.Ceiling((BackupCooldown - watch.Elapsed).TotalSeconds);
            await Task.Delay(100);
        }
        IsBackupCoolingDown = false;
        CooldownSecondsLeft = 0;
    }
}
