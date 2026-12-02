using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Kokiri_Save_Manager.Core.Models;
using Kokiri_Save_Manager.Core.Services;
using Kokiri_Save_Manager.Services;

namespace Kokiri_Save_Manager.ViewModels;

/// <summary>An instance with its backups in the export dialog (also removed instances).</summary>
public sealed class ExportInstanceChoice(string name, string tag, bool isRemoved, IReadOnlyList<BackupChoice> backups)
{
    public string Name { get; } = name;
    public string Tag { get; } = tag;
    public bool HasTag => !string.IsNullOrWhiteSpace(Tag);
    public bool IsRemoved { get; } = isRemoved;
    public IReadOnlyList<BackupChoice> Backups { get; } = backups;
    public string CountText => Backups.Count == 1 ? "1 backup" : $"{Backups.Count} backups";
}

/// <summary>
/// "Export backup": pick an instance and one of its backups; it is packed into a ZIP on the desktop and the file is
/// put on the clipboard, ready to be pasted into a chat, an e-mail or a folder.
/// </summary>
public partial class ExportBackupViewModel : ViewModelBase
{
    private readonly BackupService _backups;
    private readonly IDialogService _dialogs;

    public ExportBackupViewModel(BackupService backups, IDialogService dialogs, IEnumerable<GameInstance> knownInstances)
    {
        _backups = backups;
        _dialogs = dialogs;
        var known = knownInstances.Select(i => i.Id).ToHashSet();
        Instances = backups.ListAllBackups()
            .GroupBy(b => b.Manifest.InstanceId)
            .OrderByDescending(g => g.Max(b => b.Manifest.CreatedAt))
            .Select(g =>
            {
                var newest = g.OrderByDescending(b => b.Manifest.CreatedAt).ToList();
                return new ExportInstanceChoice(newest[0].Manifest.InstanceName, newest[0].Manifest.Tag, !known.Contains(g.Key),
                    newest.Select(b => new BackupChoice(b, isOwn: true, instanceExists: true)).ToList());
            })
            .ToList();
        SelectedInstance = Instances.FirstOrDefault();
    }

    public event Action? CloseRequested;

    public IReadOnlyList<ExportInstanceChoice> Instances { get; }
    public bool HasBackups => Instances.Count > 0;

    /// <summary>The folder the ZIP goes to (the desktop).</summary>
    public string Destination { get; init; } = BackupService.ExportDirectory;

    [ObservableProperty]
    public partial ExportInstanceChoice? SelectedInstance { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand))]
    public partial BackupChoice? SelectedBackup { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand))]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasResult))]
    public partial string ResultText { get; set; } = "";

    [ObservableProperty]
    public partial bool ResultIsError { get; set; }

    public bool HasResult => ResultText.Length > 0;

    /// <summary>Path of the last exported file.</summary>
    public string? ExportedPath { get; private set; }

    partial void OnSelectedInstanceChanged(ExportInstanceChoice? value)
    {
        SelectedBackup = value?.Backups.FirstOrDefault();
        ResultText = "";
    }

    partial void OnSelectedBackupChanged(BackupChoice? value) => ResultText = "";

    private bool CanExport() => !IsBusy && SelectedBackup is not null;

    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task ExportAsync()
    {
        var backup = SelectedBackup!;
        IsBusy = true;
        try
        {
            var path = await Task.Run(() => _backups.ExportZip(backup.Info, Destination));
            ExportedPath = path;
            var copied = await _dialogs.CopyFileToClipboardAsync(path);
            ResultIsError = false;
            ResultText = copied
                ? $"Saved as {Path.GetFileName(path)} on your desktop and copied to the clipboard – paste it into a chat, an e-mail or a folder."
                : $"Saved as {Path.GetFileName(path)} on your desktop. (It could not be put on the clipboard.)";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ResultIsError = true;
            ResultText = $"The backup could not be exported: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private Task OpenDestinationAsync() => _dialogs.OpenFolderAsync(Destination);

    [RelayCommand]
    private void Close() => CloseRequested?.Invoke();
}
