using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Kokiri_Save_Manager.Core;
using Kokiri_Save_Manager.Core.IO;
using Kokiri_Save_Manager.Core.Logging;
using Kokiri_Save_Manager.Core.Models;
using Kokiri_Save_Manager.Core.Services;
using Kokiri_Save_Manager.Services;

namespace Kokiri_Save_Manager.ViewModels;

/// <summary>Main window: actions of a slot's context menu (back up just this slot, clear it).</summary>
public partial class MainViewModel
{
    /// <summary>Context menu of a slot tile: backs up just this slot (plus account.sav / option.sav, as always).</summary>
    public Task BackupSlotAsync(InstanceItemViewModel item, SlotItemViewModel slot) =>
        BackupAsync([(item, [slot.Id])], trigger: BackupTrigger.Slot, slot: (item, slot.Id));

    public string SlotBackupCountdown(InstanceItemViewModel item, string slotId) =>
        _cooldownTrigger == BackupTrigger.Slot && _cooldownSlot is { } s && s.Item == item && s.SlotId == slotId
            ? CountdownSuffix(BackupTrigger.Slot)
            : "";

    /// <summary>
    /// Context menu "Clear slot": deletes a slot from the live save folder. A warning that this is the real save (not a
    /// backup), a second confirmation with a 5 s lock, then always a backup of the slot first – without a backup
    /// nothing is deleted.
    /// </summary>
    public async Task ClearSlotAsync(InstanceItemViewModel item, SlotItemViewModel slot)
    {
        if (IsBusy || item.SaveDirectory is not { } saveDirectory)
            return;

        var instance = item.Instance;
        if (await CheckLiveSavesAsync(instance, "Clear slot") is not { } warnings)
            return;

        var details = slot.HasInfo ? $"\n\n{slot.Id}  ·  {slot.Summary}" : "";
        var hint = warnings.Count > 0 ? "\n\n" + string.Join("\n", warnings) : "";
        if (!await _dialogs.ConfirmTwiceAsync("Clear slot",
                $"This is not a backup: {slot.Id} is the live save \"{item.Name}\" plays with.{details}\n\n" +
                $"Clearing deletes it from the save folder. A backup of this slot is made first.{hint}",
                $"Delete {slot.Id} of \"{item.Name}\" now?\n\nYou can bring it back with Load from backup.",
                verb: "Continue", secondTitle: "Confirm clearing", secondVerb: "Clear slot"))
            return;

        // The game may have been started while the questions were open.
        if (await CheckLiveSavesAsync(instance, "Clear slot") is null)
            return;

        IsBusy = true;
        try
        {
            StatusMessage = $"Backing up {slot.Id} of \"{item.Name}\" …";
            var backup = await Task.Run(() => _backups.CreateBackupAsync(instance, BackupService.Reasons.BeforeClear, [slot.Id]));
            var info = backup.Created
                ? _backups.ListBackups(instance).FirstOrDefault(b => PathUtil.PathsEqual(b.Path, backup.BackupPath))
                : null;
            if (info is null)
            {
                ShowStatusWarning($"{slot.Id} was not cleared: the backup could not be made.");
                await _dialogs.ShowMessageAsync("Clear slot", $"{slot.Id} was not cleared, because the backup could not be made." +
                                                              (backup.Message is { } why ? $"\n\n{why}" : ""));
                return;
            }

            StatusMessage = $"Clearing {slot.Id} of \"{item.Name}\" …";
            await Task.Run(() => _transfers.ClearSlotAsync(instance, saveDirectory, slot.Id, info));
            StatusMessage = $"{slot.Id} of \"{item.Name}\" cleared – a backup was made first.";
        }
        catch (Exception ex) when (ex is TransferException or IOException or UnauthorizedAccessException)
        {
            ShowStatusWarning($"{slot.Id} of \"{item.Name}\" could not be cleared – see the log.");
            await _dialogs.ShowMessageAsync("Clear slot", ex.Message);
        }
        finally
        {
            IsBusy = false;
            await item.RefreshAsync();
        }
    }

    /// <summary>
    /// The instance's program must not run while its live saves change (setting "Block while the target is running").
    /// Returns the warnings to show (e.g. "no program set"), or <c>null</c> when it is blocked – the reason was shown.
    /// </summary>
    private async Task<List<string>?> CheckLiveSavesAsync(GameInstance instance, string title)
    {
        var errors = new List<string>();
        var warnings = new List<string>();
        TransferService.CheckTargetRunning(instance, _config.Config.BlockWhileRunning, errors, warnings);
        if (errors.Count == 0)
            return warnings;
        await _dialogs.ShowMessageAsync(title, errors[0]);
        return null;
    }
}
