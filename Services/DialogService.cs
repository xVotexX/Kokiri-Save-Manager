using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using Kokiri_Save_Manager.Core.Logging;
using Kokiri_Save_Manager.Core.Models;
using Kokiri_Save_Manager.ViewModels;
using Kokiri_Save_Manager.Views;

namespace Kokiri_Save_Manager.Services;

public sealed class DialogService : IDialogService
{
    private static Window Owner
    {
        get
        {
            var desktop = (IClassicDesktopStyleApplicationLifetime)Application.Current!.ApplicationLifetime!;
            return desktop.Windows.LastOrDefault(w => w.IsActive) ?? desktop.MainWindow!;
        }
    }

    public Task<GameInstance?> ShowInstanceEditorAsync(InstanceEditorViewModel viewModel)
    {
        var window = new InstanceEditorWindow { DataContext = viewModel };
        viewModel.CloseRequested += result => window.Close(result);
        return window.ShowDialog<GameInstance?>(Owner);
    }

    public Task ShowTransferAsync(TransferViewModel viewModel)
    {
        var window = new TransferWindow { DataContext = viewModel };
        viewModel.CloseRequested += () => window.Close();
        return window.ShowDialog(Owner);
    }

    public Task ShowRestoreAsync(RestoreViewModel viewModel)
    {
        var window = new RestoreWindow { DataContext = viewModel };
        viewModel.CloseRequested += () => window.Close();
        return window.ShowDialog(Owner);
    }

    public Task ShowExportBackupAsync(ExportBackupViewModel viewModel)
    {
        var window = new ExportBackupWindow { DataContext = viewModel };
        viewModel.CloseRequested += () => window.Close();
        return window.ShowDialog(Owner);
    }

    public Task ShowDeleteBackupsAsync(DeleteBackupsViewModel viewModel)
    {
        var window = new DeleteBackupsWindow { DataContext = viewModel };
        viewModel.CloseRequested += () => window.Close();
        return window.ShowDialog(Owner);
    }

    public Task ShowAboutAsync(AboutViewModel viewModel)
    {
        var window = new AboutWindow { DataContext = viewModel };
        viewModel.CloseRequested += () => window.Close();
        return window.ShowDialog(Owner);
    }

    public async Task<bool> CopyFileToClipboardAsync(string path)
    {
        var owner = Owner;
        if (owner.Clipboard is not { } clipboard || await owner.StorageProvider.TryGetFileFromPathAsync(path) is not { } file)
            return false;
        try
        {
            await clipboard.SetFileAsync(file);
            return true;
        }
        catch (Exception e)
        {
            Log.Debug("Export", $"The file could not be put on the clipboard: {path}", e);
            return false; // not every platform / desktop supports files on the clipboard
        }
    }

    public Task ShowSettingsAsync(SettingsViewModel viewModel)
    {
        var window = new SettingsWindow { DataContext = viewModel };
        viewModel.CloseRequested += window.CloseConfirmed;
        return window.ShowDialog(Owner);
    }

    public async Task<bool> ConfirmAsync(string title, string message, string confirmText = "Yes", string cancelText = "Cancel",
        bool destructive = false, int confirmDelaySeconds = 0)
    {
        var dialog = new MessageDialog(title, message, confirmText, cancelText, destructive, confirmDelaySeconds);
        return await dialog.ShowDialog<bool?>(Owner) == true;
    }

    public Task ShowMessageAsync(string title, string message) =>
        new MessageDialog(title, message, "OK", cancelText: null).ShowDialog<bool?>(Owner);

    public async Task<string?> PickFolderAsync(string title, string? startPath = null)
    {
        var storage = Owner.StorageProvider;
        IStorageFolder? start = null;
        if (!string.IsNullOrWhiteSpace(startPath) && Directory.Exists(startPath))
            start = await storage.TryGetFolderFromPathAsync(startPath);

        var result = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            SuggestedStartLocation = start,
        });
        return result.Count > 0 ? result[0].TryGetLocalPath() : null;
    }

    /// <summary>Picks an executable. On Windows the list shows programs first; elsewhere programs have no common extension.</summary>
    public async Task<string?> PickFileAsync(string title, string? startPath = null)
    {
        var storage = Owner.StorageProvider;
        IStorageFolder? start = null;
        if (!string.IsNullOrWhiteSpace(startPath) && Directory.Exists(startPath))
            start = await storage.TryGetFolderFromPathAsync(startPath);

        var result = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            SuggestedStartLocation = start,
            FileTypeFilter = OperatingSystem.IsWindows()
                ? [new FilePickerFileType("Programs") { Patterns = ["*.exe"] }, FilePickerFileTypes.All]
                : [FilePickerFileTypes.All],
        });
        return result.Count > 0 ? result[0].TryGetLocalPath() : null;
    }

    public async Task OpenFolderAsync(string path)
    {
        Directory.CreateDirectory(path);
        await Owner.Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(path));
    }
}
