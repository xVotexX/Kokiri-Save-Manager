using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Kokiri_Save_Manager.Core;
using Kokiri_Save_Manager.Core.IO;
using Kokiri_Save_Manager.Core.Logging;
using Kokiri_Save_Manager.Core.Models;
using Kokiri_Save_Manager.Core.Services;
using Kokiri_Save_Manager.Services;

namespace Kokiri_Save_Manager.ViewModels;

/// <summary>Main window: the automatic backup check at the start, with progress in the status bar.</summary>
public partial class MainViewModel
{
    /// <summary>
    /// Setting "Check backups at start": all backups (default) or the newest backup of every instance, on every start.
    /// Runs in the background; progress and result are shown in the status bar, problems also on the instance cards
    /// and in the log.
    /// </summary>
    private async Task CheckBackupsAtStartAsync()
    {
        var mode = Enum.TryParse<BackupCheckMode>(_config.Config.BackupCheck, true, out var m) ? m : BackupCheckMode.All;
        if (mode == BackupCheckMode.Off)
            return;
        try
        {
            var list = await Task.Run(() => mode == BackupCheckMode.All ? _backups.ListAllBackups() : _backups.NewestPerInstance());
            if (list.Count == 0)
                return;

            BackupCheckTotal = list.Count;
            BackupCheckDone = 0;
            IsCheckingBackups = true;
            ShowCheckStatus($"Checking backups … 0 / {list.Count}");
            var progress = new Progress<int>(done =>
            {
                if (!IsCheckingBackups)
                    return; // a late report after the result
                BackupCheckDone = done;
                ShowCheckStatus($"Checking backups … {done} / {list.Count}");
            });
            var result = await Task.Run(() => _backups.VerifyAsync(list, progress));
            IsCheckingBackups = false;

            if (result.AllIntact)
                ShowCheckStatus(result.Checked == 1 ? "Backup check: the backup is intact." : $"Backup check: all {result.Checked} backups are intact.");
            else
                ShowStatusWarning($"Backup check: {result.Damaged.Count} of {result.Checked} backup(s) are damaged – see the log.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            IsCheckingBackups = false;
            Log.Warning("Backup", "The backup check at start could not be completed", ex);
            ShowStatusWarning("The backup check could not be completed – see the log.");
        }
    }

    /// <summary>Last status text of the backup check: progress only replaces its own text, not another action's.</summary>
    private string? _checkStatus;

    private void ShowCheckStatus(string text)
    {
        if (_checkStatus is not null && StatusMessage != _checkStatus)
            return;
        StatusMessage = _checkStatus = text;
    }

    /// <summary>The automatic backup check is running (progress bar in the status bar).</summary>
    [ObservableProperty]
    public partial bool IsCheckingBackups { get; set; }

    [ObservableProperty]
    public partial int BackupCheckDone { get; set; }

    [ObservableProperty]
    public partial int BackupCheckTotal { get; set; } = 1;
}
