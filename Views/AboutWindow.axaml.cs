using Avalonia.Controls;
using Kokiri_Save_Manager.Core.Logging;
using Kokiri_Save_Manager.ViewModels;

namespace Kokiri_Save_Manager.Views;

public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();
        DownloadButton.Click += async (_, _) => await OpenDownloadAsync();
        // Opening "About" checks right away (only when an update source is set up).
        Opened += async (_, _) =>
        {
            if (DataContext is AboutViewModel vm && vm.CheckForUpdatesCommand.CanExecute(null))
                await vm.CheckForUpdatesCommand.ExecuteAsync(null);
        };
    }

    /// <summary>Opens the release page of the new version in the browser.</summary>
    private async Task OpenDownloadAsync()
    {
        if (DataContext is not AboutViewModel { Latest.Url: { } url })
            return;
        Log.Info("Update", $"Opening the release page {url}");
        try
        {
            await Launcher.LaunchUriAsync(new Uri(url));
        }
        catch (Exception ex)
        {
            Log.Warning("Update", $"The release page could not be opened ({url})", ex);
        }
    }
}
