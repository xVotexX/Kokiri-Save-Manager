using Kokiri_Save_Manager.Core.Models;
using Kokiri_Save_Manager.ViewModels;

namespace Kokiri_Save_Manager.Services;

/// <summary>Abstraction for windows/dialogs so view models don't know about Avalonia windows.</summary>
public interface IDialogService
{
    Task<GameInstance?> ShowInstanceEditorAsync(InstanceEditorViewModel viewModel);
    Task ShowTransferAsync(TransferViewModel viewModel);
    Task ShowRestoreAsync(RestoreViewModel viewModel);
    Task ShowSettingsAsync(SettingsViewModel viewModel);
    Task ShowExportBackupAsync(ExportBackupViewModel viewModel);
    Task ShowDeleteBackupsAsync(DeleteBackupsViewModel viewModel);
    Task ShowAboutAsync(AboutViewModel viewModel);

    /// <summary>Puts a file on the clipboard (to paste it e.g. into a chat or a folder). False if that is not possible.</summary>
    Task<bool> CopyFileToClipboardAsync(string path);

    /// <param name="destructive">Red confirm button; Enter does not confirm.</param>
    /// <param name="confirmDelaySeconds">Keeps the confirm button disabled for this many seconds.</param>
    Task<bool> ConfirmAsync(string title, string message, string confirmText = "Yes", string cancelText = "Cancel",
        bool destructive = false, int confirmDelaySeconds = 0);
    Task ShowMessageAsync(string title, string message);
    Task<string?> PickFolderAsync(string title, string? startPath = null);
    Task<string?> PickFileAsync(string title, string? startPath = null);
    Task OpenFolderAsync(string path);
}
