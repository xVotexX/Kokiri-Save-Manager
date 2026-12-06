using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Kokiri_Save_Manager.Core;
using Kokiri_Save_Manager.Core.Services;

namespace Kokiri_Save_Manager.ViewModels;

/// <summary>One line of release notes.</summary>
public sealed record NoteLine(string Text, bool IsHeading, bool IsBullet, bool IsGap)
{
    public bool IsParagraph => !IsHeading && !IsBullet && !IsGap;

    public static IReadOnlyList<NoteLine> Parse(string markdown)
    {
        var lines = new List<NoteLine>();
        foreach (var raw in markdown.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0)
            {
                if (lines.Count > 0 && !lines[^1].IsGap)
                    lines.Add(new NoteLine("", false, false, true));
                continue;
            }
            if (line.StartsWith('#'))
                lines.Add(new NoteLine(Clean(line.TrimStart('#')), true, false, false));
            else if (line.StartsWith("- ") || line.StartsWith("* ") || line.StartsWith("+ "))
                lines.Add(new NoteLine(Clean(line[2..]), false, true, false));
            else
                lines.Add(new NoteLine(Clean(line), false, false, false));
        }
        if (lines.Count > 0 && lines[^1].IsGap)
            lines.RemoveAt(lines.Count - 1);
        return lines;
    }

    private static string Clean(string text) => text.Replace("**", "").Replace("__", "").Replace("`", "").Trim();
}

/// <summary>One version in the changelog: a drop-down of its own with the release notes.</summary>
public partial class ReleaseViewModel(ReleaseInfo release, bool isCurrent) : ViewModelBase
{
    public ReleaseInfo Release { get; } = release;
    public string VersionText => "v" + Release.Version;
    public string Title => Release.Title.TrimStart('v', 'V') == Release.Version ? "" : Release.Title;
    public bool HasTitle => Title.Length > 0;
    public string DateText => Release.PublishedAt is { } date ? DateDisplay.Exact(date.LocalDateTime) : "";

    /// <summary>The notes as lines: "# Heading" bold, "- item" / "* item" with a bullet, ** and ` removed (a small Markdown subset).</summary>
    public IReadOnlyList<NoteLine> NoteLines { get; } = NoteLine.Parse(release.Notes.Length > 0 ? release.Notes : "No release notes for this version.");
    public bool IsCurrent { get; } = isCurrent;
    public bool IsPrerelease => Release.IsPrerelease;

    [ObservableProperty]
    public partial bool IsExpanded { get; set; }
}

/// <summary>
/// The "About" window (click on the version badge): update status at the top, the changelog of all versions,
/// credits and the version details.
/// </summary>
public partial class AboutViewModel : ViewModelBase
{
    private readonly UpdateService _updates;

    public AboutViewModel(UpdateService? updates = null)
    {
        _updates = updates ?? new UpdateService();
        State = _updates.IsSetUp ? UpdateState.NotChecked : UpdateState.NoReleases;
    }

    public string VersionText => AppInfo.DisplayVersion;
    public string Version => AppInfo.Version;
    public string SystemText => $"{RuntimeInformation.OSDescription.Trim()} ({RuntimeInformation.OSArchitecture})";
    public string RuntimeText => $".NET {Environment.Version}";

    public event Action? CloseRequested;

    /// <summary>Raised after every update check (the main window updates its version badge).</summary>
    public event Action<UpdateCheckResult>? Checked;

    [RelayCommand]
    private void Close() => CloseRequested?.Invoke();

    // ---- Update status (panel at the top) ----

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(StatusDetail), nameof(HasStatusDetail), nameof(HasDownload), nameof(IsUpToDate), nameof(IsUpdateAvailable),
        nameof(IsNeutral), nameof(IsFailed), nameof(ChangelogHint))]
    public partial UpdateState State { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(StatusDetail), nameof(HasStatusDetail), nameof(HasDownload), nameof(IsNeutral), nameof(IsUpToDate), nameof(IsUpdateAvailable), nameof(IsFailed))]
    [NotifyCanExecuteChangedFor(nameof(CheckForUpdatesCommand))]
    public partial bool IsChecking { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(StatusDetail), nameof(HasStatusDetail), nameof(HasDownload))]
    public partial ReleaseInfo? Latest { get; set; }

    private string? _error;

    public string StatusText => IsChecking ? "Checking for updates" : State switch
    {
        UpdateState.UpToDate => "Up to date",
        UpdateState.UpdateAvailable => $"Update available: v{Latest?.Version}",
        UpdateState.NoReleases => "No release published yet",
        UpdateState.Failed => "The update check failed",
        _ => "Updates not checked yet",
    };

    public string StatusDetail => IsChecking ? "Looking for new releases …" : State switch
    {
        UpdateState.UpToDate => "You have the newest version.",
        UpdateState.NoReleases => "Updates are found here once the first release is out.",
        UpdateState.Failed => _error ?? "",
        _ => "", // the version number is already shown in the header
    };

    public bool HasStatusDetail => StatusDetail.Length > 0;

    public bool IsUpToDate => !IsChecking && State == UpdateState.UpToDate;
    public bool IsUpdateAvailable => !IsChecking && State == UpdateState.UpdateAvailable;
    public bool IsFailed => !IsChecking && State == UpdateState.Failed;
    public bool IsNeutral => IsChecking || State is UpdateState.NotChecked or UpdateState.NoReleases;
    /// <summary>A new version can be downloaded: the check button turns into "Download".</summary>
    public bool HasDownload => IsUpdateAvailable && Latest?.Url is not null;

    private bool CanCheckForUpdates() => _updates.IsSetUp && !IsChecking;

    [RelayCommand(CanExecute = nameof(CanCheckForUpdates))]
    private async Task CheckForUpdatesAsync()
    {
        IsChecking = true;
        try
        {
            var result = await _updates.CheckAsync(Version);
            _error = result.Error;
            Latest = result.Latest;
            if (result.State != UpdateState.Failed || Releases.Count == 0)
            {
                Releases.Clear();
                foreach (var release in result.Releases)
                    Releases.Add(new ReleaseViewModel(release, UpdateService.CompareVersions(release.Version, Version) == 0));
                if (Releases.Count > 0)
                    Releases[0].IsExpanded = true; // the newest notes are open right away
            }
            State = result.State;
            Checked?.Invoke(result);
        }
        finally
        {
            IsChecking = false;
            OnPropertyChanged(nameof(HasReleases));
            OnPropertyChanged(nameof(ChangelogHint));
        }
    }

    // ---- Changelog: one drop-down, inside it one per version ----

    public ObservableCollection<ReleaseViewModel> Releases { get; } = [];
    public bool HasReleases => Releases.Count > 0;

    [ObservableProperty]
    public partial bool IsChangelogOpen { get; set; }

    /// <summary>Shown inside the changelog while there are no release notes.</summary>
    public string ChangelogHint => State switch
    {
        UpdateState.NoReleases => "The release notes of every version will appear here once releases are published.",
        UpdateState.Failed => "The release notes could not be loaded. Try \"Check for updates\" again later.",
        _ => "The release notes are loaded with \"Check for updates\".",
    };
}
