using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Kokiri_Save_Manager.Core;
using Kokiri_Save_Manager.Core.IO;
using Kokiri_Save_Manager.Core.Logging;
using Kokiri_Save_Manager.Core.Models;
using Kokiri_Save_Manager.Core.Services;
using Kokiri_Save_Manager.Services;

namespace Kokiri_Save_Manager.ViewModels;

/// <summary>Main window: update check at the start, the version badge and the About window.</summary>
public partial class MainViewModel
{
    /// <summary>The newer version found by the last update check; <c>null</c> = none (or not checked).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsUpdateAvailable), nameof(VersionTooltip))]
    public partial ReleaseInfo? AvailableUpdate { get; set; }

    public bool IsUpdateAvailable => AvailableUpdate is not null;

    public string VersionTooltip => AvailableUpdate is { } update ? $"Update available: v{update.Version} - click for details" : "About";

    /// <summary>Quietly in the background after the start (only once releases are published).</summary>
    private async Task CheckForUpdateAtStartAsync()
    {
        if (!_updates.IsSetUp)
            return;
        var result = await _updates.CheckAsync(AppInfo.Version);
        if (result.State != UpdateState.Failed)
            AvailableUpdate = result.Latest;
    }

    // ---- About (click on the version badge) ----

    [RelayCommand]
    private Task ShowAboutAsync()
    {
        // A check in the About window updates the badge, too.
        var about = new AboutViewModel(_updates);
        about.Checked += result =>
        {
            if (result.State != UpdateState.Failed)
                AvailableUpdate = result.Latest;
        };
        return _dialogs.ShowAboutAsync(about);
    }
}
