using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Kokiri_Save_Manager.Core;
using Kokiri_Save_Manager.Core.IO;
using Kokiri_Save_Manager.Core.Logging;
using Kokiri_Save_Manager.Core.Saves;
using Kokiri_Save_Manager.Core.Services;
using Kokiri_Save_Manager.Services;
using Kokiri_Save_Manager.ViewModels;
using Kokiri_Save_Manager.Views;

namespace Kokiri_Save_Manager;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            StartLogging();
            CleanUpTemporaryFiles();

            // Composition Root
            var config = new ConfigStore();
            var locator = new SaveFileLocator();
            var inspector = new InstanceInspector(locator, new SlotReader());
            var backups = new BackupService(config, locator);
            var transfers = new TransferService();
            var dialogs = new DialogService();
            var theme = new ThemeService();
            theme.Apply(config.Config.Theme);
            Log.Info("App", $"Config: {AppPaths.ConfigFile} | {config.Config.Instances.Count} instance(s) | backups in {backups.BackupRoot}");
            Log.DeleteOldFiles(config.Config.LogKeepDays);
            Log.Debug("App", $"Settings: theme {config.Config.Theme}, dates {config.Config.DateFormat}, backup check {config.Config.BackupCheck}, " +
                             $"block while running {config.Config.BlockWhileRunning}, keep logs {(config.Config.LogKeepDays > 0 ? config.Config.LogKeepDays + " days" : "forever")}");

            desktop.MainWindow = new MainWindow
            {
                DataContext = new MainViewModel(config, locator, inspector, backups, transfers, dialogs, theme),
            };
            desktop.Exit += (_, _) => Log.Info("App", "Closed.");
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>Log files, start information and every unhandled error.</summary>
    private static void StartLogging()
    {
        Log.Initialize(AppPaths.LogDirectory);
        Log.Info("App", $"Kokiri Save Manager {AppInfo.DisplayVersion} started | {RuntimeInformation.OSDescription} | .NET {Environment.Version}");

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Log.Error("App", "Unhandled error - the app has to close", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.Error("App", "Unhandled error in a background task", e.Exception);
            e.SetObserved();
        };
        Dispatcher.UIThread.UnhandledException += (_, e) => Log.Error("App", "Unhandled error", e.Exception);
    }

    /// <summary>
    /// Temporary files: old screenshots are removed. Rollback folders only remain when a transfer could not be
    /// undone completely – they hold the user's original files, so they are never deleted, only pointed out.
    /// </summary>
    private static void CleanUpTemporaryFiles()
    {
        ScreenshotFiles.CleanUp();
        if (!Directory.Exists(AppPaths.TempDirectory))
            return;
        foreach (var rollback in Directory.EnumerateDirectories(AppPaths.TempDirectory, "rollback-*"))
            Log.Warning("App", $"A failed transfer left the original files in {rollback}. Check them and delete the folder when it is no longer needed.");
    }
}
