using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Kokiri_Save_Manager.Core.IO;
using Kokiri_Save_Manager.Core.Logging;
using Kokiri_Save_Manager.Services;

namespace Kokiri_Save_Manager.ViewModels;

/// <summary>One line in the log console.</summary>
public sealed class LogEntryViewModel(LogEntry entry)
{
    public LogEntry Entry { get; } = entry;
    public string Time => Entry.Time.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
    public string Level => Entry.LevelText;
    public string Category => $"[{Entry.Category}]";
    public string Message => Entry.Message;

    /// <summary>The message with paths kept together, so a long path never breaks right after "C:".</summary>
    public string DisplayMessage => PathText.NoBreakPaths(Entry.Message);
    public bool IsSuccess => Entry.Level == LogLevel.Success;
    public bool IsWarning => Entry.Level == LogLevel.Warning;
    public bool IsError => Entry.Level == LogLevel.Error;
    public bool IsDebug => Entry.Level == LogLevel.Debug;
}

/// <summary>
/// The session log shown in the main window's log popup. Follows <see cref="Log"/> live; entries logged on
/// background threads are moved to the UI thread.
/// </summary>
public partial class LogViewModel : ViewModelBase
{
    /// <summary>The console keeps the newest lines; everything is in the log file anyway.</summary>
    private const int Limit = 2000;

    private readonly IDialogService _dialogs;

    public LogViewModel(IDialogService dialogs)
    {
        _dialogs = dialogs;
        foreach (var entry in Log.SessionEntries.TakeLast(Limit))
            _all.Add(new LogEntryViewModel(entry));
        Rebuild();
        Log.EntryAdded += OnEntryAdded;
    }

    /// <summary>Every line of the session (debug included); <see cref="Entries"/> is what the console shows.</summary>
    private readonly List<LogEntryViewModel> _all = [];

    public ObservableCollection<LogEntryViewModel> Entries { get; } = [];

    /// <summary>Show the debug lines in the console (off by default; the file always contains them).</summary>
    [ObservableProperty]
    public partial bool ShowDebug { get; set; }

    partial void OnShowDebugChanged(bool value) => Rebuild();

    private bool IsShown(LogEntryViewModel entry) => ShowDebug || !entry.IsDebug;

    private void Rebuild()
    {
        Entries.Clear();
        foreach (var entry in _all.Where(IsShown))
            Entries.Add(entry);
        NotifyCounts();
    }

    private void NotifyCounts()
    {
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(DebugToggleTip));
    }

    private int HiddenDebugCount => ShowDebug ? 0 : _all.Count - Entries.Count;

    /// <summary>E.g. "12 entries · 40 debug hidden".</summary>
    public string CountText => (Entries.Count == 1 ? "1 entry" : $"{Entries.Count} entries")
                               + (HiddenDebugCount > 0 ? $"  ·  {HiddenDebugCount} debug hidden" : "");

    public bool IsEmpty => Entries.Count == 0;

    public string DebugToggleTip => ShowDebug
        ? "Hide the debug lines (they stay in the log file)"
        : "Show the debug lines: every single step, for bug reports (always in the log file)";

    public string FileText => Log.CurrentFile is { } file ? $"Saved to {file}" : "This session is not written to a file.";
    public bool HasLogFolder => Log.Directory is not null;

    /// <summary>The popup is open: new warnings / errors are seen right away.</summary>
    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    /// <summary>A warning or error was logged while the popup was closed (shown as a dot on the LOG button).</summary>
    [ObservableProperty]
    public partial bool HasUnseenProblems { get; set; }

    [ObservableProperty]
    public partial bool UnseenIsError { get; set; }

    partial void OnIsOpenChanged(bool value)
    {
        if (!value)
            return;
        HasUnseenProblems = false;
        UnseenIsError = false;
        OnPropertyChanged(nameof(FileText)); // the day may have changed
    }

    private void OnEntryAdded(LogEntry entry)
    {
        if (Dispatcher.UIThread.CheckAccess())
            Add(entry);
        else
            Dispatcher.UIThread.Post(() => Add(entry));
    }

    private void Add(LogEntry entry)
    {
        var line = new LogEntryViewModel(entry);
        _all.Add(line);
        if (IsShown(line))
            Entries.Add(line);
        while (_all.Count > Limit)
        {
            var oldest = _all[0];
            _all.RemoveAt(0);
            if (Entries.Count > 0 && ReferenceEquals(Entries[0], oldest))
                Entries.RemoveAt(0);
        }
        NotifyCounts();

        if (!IsOpen && entry.Level is LogLevel.Warning or LogLevel.Error)
        {
            HasUnseenProblems = true;
            UnseenIsError |= entry.Level == LogLevel.Error;
        }
    }

    /// <summary>The lines the console shows (debug only when shown), in the same format as the log file – for the clipboard.</summary>
    public string AllText() => string.Join(Environment.NewLine, Entries.Select(e => e.Entry.Format()));

    [RelayCommand]
    private async Task OpenFolderAsync()
    {
        if (Log.Directory is { } directory)
            await _dialogs.OpenFolderAsync(directory);
    }
}
