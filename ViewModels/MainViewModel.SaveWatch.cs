using Kokiri_Save_Manager.Core.Logging;
using Kokiri_Save_Manager.Core.Models;
using Kokiri_Save_Manager.Core.Services;

namespace Kokiri_Save_Manager.ViewModels;

/// <summary>
/// Main window: the save folders are watched. When the game saves, the instance's card refreshes by itself, and –
/// depending on the setting "Back up new saves" – the newly saved slots are backed up.
/// </summary>
public partial class MainViewModel
{
    /// <summary>Instances being looked at right now, and those that changed again meanwhile.</summary>
    private readonly HashSet<InstanceItemViewModel> _checking = [], _changedAgain = [];

    /// <summary>
    /// The manager itself is writing into save folders (transfer, restore, clearing a slot). Changes caused by that
    /// are not new saves of the game; the card is refreshed by the action itself.
    /// </summary>
    private int _ownWrites;

    private IDisposable OwnWrites()
    {
        _ownWrites++;
        return new Release(() => _ownWrites--);
    }

    private sealed class Release(Action action) : IDisposable
    {
        public void Dispose() => action();
    }

    private async void OnSavesChanged(InstanceItemViewModel item)
    {
        try
        {
            await HandleSavesChangedAsync(item);
        }
        catch (Exception ex)
        {
            Log.Warning("Watch", $"A change of \"{item.Name}\" could not be handled", ex);
        }
    }

    private async Task HandleSavesChangedAsync(InstanceItemViewModel item)
    {
        if (!_checking.Add(item))
        {
            _changedAgain.Add(item); // looked at once more when the current round is done
            return;
        }
        try
        {
            do
            {
                _changedAgain.Remove(item);
                // Wait while the manager itself works on the saves (or the card is loading anyway).
                while (IsBusy || _ownWrites > 0 || item.IsLoading)
                {
                    await Task.Delay(SaveWatcher.QuietTime);
                    if (!Instances.Contains(item))
                        return;
                }
                if (!Instances.Contains(item))
                    return;
                await LookAtChangedSavesAsync(item);
            }
            while (_changedAgain.Contains(item));
        }
        finally
        {
            _checking.Remove(item);
        }
    }

    private async Task LookAtChangedSavesAsync(InstanceItemViewModel item)
    {
        var before = item.SaveTimes();
        await item.RefreshAsync();

        // A new save: a slot that did not exist or whose save time changed (the game writes it on every save,
        // also when it overwrites an existing slot).
        var newSaves = item.Slots
            .Where(s => s.SavedAt is { } savedAt && (!before.TryGetValue(s.Id, out var old) || old != savedAt))
            .ToList();
        if (newSaves.Count == 0)
            return;

        var described = string.Join(", ", newSaves.Select(s => $"{s.Id} ({(s.IsAutoSave ? "autosave" : "manual save")})"));
        Log.Info("Saves", $"New save in \"{item.Name}\": {described}");

        var mode = Enum.TryParse<NewSaveBackupMode>(_config.Config.AutoBackupNewSaves, true, out var m) ? m : NewSaveBackupMode.ManualSaves;
        var toBackUp = newSaves
            .Where(s => mode == NewSaveBackupMode.All
                        || (mode == NewSaveBackupMode.AutoSaves && s.IsAutoSave)
                        || (mode == NewSaveBackupMode.ManualSaves && !s.IsAutoSave))
            .Select(s => s.Id)
            .ToList();
        var ids = string.Join(", ", newSaves.Select(s => s.Id));
        if (toBackUp.Count == 0)
        {
            StatusMessage = $"New save in {ids} of \"{item.Name}\".";
            return;
        }

        IsBusy = true;
        try
        {
            var result = await Task.Run(() => _backups.CreateBackupAsync(item.Instance, BackupService.Reasons.NewSave, toBackUp));
            if (result.Created)
                StatusMessage = $"New save in {ids} of \"{item.Name}\" – backed up.";
            else
                ShowStatusWarning($"New save in {ids} of \"{item.Name}\" – the backup failed: {result.Message}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Log.Warning("Backup", $"The new save of \"{item.Name}\" could not be backed up", ex);
            ShowStatusWarning($"New save in {ids} of \"{item.Name}\" – the backup failed, see the log.");
        }
        finally
        {
            IsBusy = false;
        }
        await item.RefreshAsync(); // "Latest backup" on the card
    }
}
