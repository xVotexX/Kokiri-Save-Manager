using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Kokiri_Save_Manager.Core.IO;
using Kokiri_Save_Manager.Core.Models;
using Kokiri_Save_Manager.Core.Services;
using Kokiri_Save_Manager.Services;

namespace Kokiri_Save_Manager.ViewModels;

/// <summary>One backup in the "Delete backups" list.</summary>
public sealed partial class BackupEntryViewModel(BackupInfo info, bool instanceExists) : ObservableObject
{
    public BackupInfo Info { get; } = info;
    public string Path => Info.Path;
    public string InstanceName => Info.Manifest.InstanceName;
    public bool IsOrphan { get; } = !instanceExists;
    public string CreatedText => DateDisplay.Format(Info.Manifest.CreatedAt.LocalDateTime);
    public string CreatedExact => DateDisplay.Exact(Info.Manifest.CreatedAt.LocalDateTime);

    public string Details
    {
        get
        {
            var m = Info.Manifest;
            var reason = BackupService.Reasons.Describe(m.Reason);
            var slots = m.Slots.Count switch { 0 => "account only", 1 => m.Slots[0], var n => $"{n} slots" };
            return $"{reason}  ·  {slots}  ·  {ByteSize.Format(m.Files.Sum(f => f.Size))}";
        }
    }

    /// <summary>Everything after the name in one line, e.g. "2 hours ago · Manual · slot_00 · 129.5 KB".</summary>
    public string InlineDetails => $"{CreatedText}  ·  {Details}";

    public event Action? CheckedChanged;

    [ObservableProperty] public partial bool IsChecked { get; set; }

    partial void OnIsCheckedChanged(bool value) => CheckedChanged?.Invoke();
}

/// <summary>Dangerous actions are confirmed twice; the second confirm button stays disabled for 5 seconds.</summary>
public static class DangerPrompts
{
    public static async Task<bool> ConfirmTwiceAsync(this IDialogService dialogs, string title, string first, string second,
        string verb = "Delete", string secondTitle = "Confirm deletion", string secondVerb = "Delete permanently") =>
        await dialogs.ConfirmAsync(title, first, verb, destructive: true)
        && await dialogs.ConfirmAsync(secondTitle, second, secondVerb, destructive: true, confirmDelaySeconds: 5);

    /// <summary>E.g. "4 backups of 2 instances · 1.2 MB".</summary>
    public static string Summarize(IReadOnlyCollection<BackupInfo> backups)
    {
        if (backups.Count == 0)
            return "No backups yet";
        var instances = backups.Select(b => b.Manifest.InstanceId).Distinct().Count();
        var size = ByteSize.Format(backups.Sum(b => b.Manifest.Files.Sum(f => f.Size)));
        return $"{backups.Count} backup{(backups.Count == 1 ? "" : "s")} of {instances} instance{(instances == 1 ? "" : "s")}  ·  {size}";
    }
}

/// <summary>
/// "Delete backups" window (from the settings' danger zone): pick single backups of any instance – also of removed
/// ones – or delete all of them. Deleting happens immediately, after two confirmations.
/// </summary>
public partial class DeleteBackupsViewModel : ViewModelBase
{
    private readonly BackupService _backups;
    private readonly IDialogService _dialogs;
    private readonly HashSet<Guid> _knownInstanceIds;

    public DeleteBackupsViewModel(BackupService backups, IDialogService dialogs, IEnumerable<GameInstance> knownInstances)
    {
        _backups = backups;
        _dialogs = dialogs;
        _knownInstanceIds = knownInstances.Select(i => i.Id).ToHashSet();
        LoadBackups();
    }

    public event Action? CloseRequested;

    /// <summary>True when backups were deleted (settings and main window refresh their backup info).</summary>
    public bool BackupsDeleted { get; private set; }

    /// <summary>Short summary for the status bar.</summary>
    public string? Summary { get; private set; }

    public ObservableCollection<BackupEntryViewModel> Backups { get; } = [];
    public bool HasBackups => Backups.Count > 0;
    public int CheckedBackupCount => Backups.Count(b => b.IsChecked);
    public string BackupRoot => _backups.BackupRoot;
    public string BackupSummary => DangerPrompts.Summarize(Backups.Select(b => b.Info).ToList());

    public string DeleteSelectedText => CheckedBackupCount switch
    {
        0 => "Delete selected",
        1 => "Delete 1 backup",
        var n => $"Delete {n} backups",
    };

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeleteSelectedBackupsCommand), nameof(DeleteAllBackupsCommand))]
    public partial bool IsDeleting { get; set; }

    private void LoadBackups()
    {
        foreach (var entry in Backups)
            entry.CheckedChanged -= OnBackupCheckedChanged;
        Backups.Clear();
        foreach (var info in _backups.ListAllBackups())
        {
            var entry = new BackupEntryViewModel(info, _knownInstanceIds.Contains(info.Manifest.InstanceId));
            entry.CheckedChanged += OnBackupCheckedChanged;
            Backups.Add(entry);
        }
        OnPropertyChanged(nameof(HasBackups));
        OnPropertyChanged(nameof(BackupSummary));
        OnBackupCheckedChanged();
    }

    private void OnBackupCheckedChanged()
    {
        OnPropertyChanged(nameof(CheckedBackupCount));
        OnPropertyChanged(nameof(DeleteSelectedText));
        DeleteSelectedBackupsCommand.NotifyCanExecuteChanged();
        DeleteAllBackupsCommand.NotifyCanExecuteChanged();
    }

    private bool CanDeleteSelected() => !IsDeleting && CheckedBackupCount > 0;
    private bool CanDeleteAll() => !IsDeleting && Backups.Count > 0;

    [RelayCommand(CanExecute = nameof(CanDeleteSelected))]
    private async Task DeleteSelectedBackupsAsync()
    {
        var selected = Backups.Where(b => b.IsChecked).ToList();
        var list = string.Join("\n", selected.Take(12).Select(b => $"  • {b.InstanceName} – {b.CreatedExact}"))
                   + (selected.Count > 12 ? $"\n  … and {selected.Count - 12} more" : "");
        var what = selected.Count == 1 ? "this backup" : $"these {selected.Count} backups";

        if (!await _dialogs.ConfirmTwiceAsync(
                "Delete backups", $"Delete {what}?\n\n{list}",
                $"{selected.Count} backup{(selected.Count == 1 ? "" : "s")} will be deleted permanently. This cannot be undone."))
            return;
        await RunDeleteAsync(() => _backups.DeleteBackups(selected.Select(b => b.Path)));
    }

    [RelayCommand(CanExecute = nameof(CanDeleteAll))]
    private async Task DeleteAllBackupsAsync()
    {
        if (!await _dialogs.ConfirmTwiceAsync(
                "Delete all backups",
                $"Delete ALL backups of every instance – including instances that were removed from the list?\n\n{BackupSummary}\nFolder: {PathText.NoBreak(BackupRoot)}",
                $"All {Backups.Count} backups will be deleted permanently. This cannot be undone."))
            return;
        await RunDeleteAsync(_backups.DeleteAllBackups);
    }

    private async Task RunDeleteAsync(Func<BackupDeleteResult> delete)
    {
        IsDeleting = true;
        BackupDeleteResult result;
        try
        {
            result = await Task.Run(delete);
        }
        finally
        {
            IsDeleting = false;
        }

        BackupsDeleted |= result.Deleted > 0;
        Summary = $"{result.Deleted} backup{(result.Deleted == 1 ? "" : "s")} deleted.";
        LoadBackups();
        if (result.Errors.Count > 0)
            await _dialogs.ShowMessageAsync("Delete backups",
                $"{result.Deleted} backup(s) deleted.\n\nProblems:\n" + string.Join("\n", result.Errors));
    }

    [RelayCommand]
    private void Close() => CloseRequested?.Invoke();
}
