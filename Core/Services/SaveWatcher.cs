using Kokiri_Save_Manager.Core.Logging;

namespace Kokiri_Save_Manager.Core.Services;

/// <summary>
/// Watches the save folder of an instance for changed save files (*.sav, also in the slot folders). A game writes
/// several files when it saves, so <see cref="Changed"/> is raised only once things are quiet again
/// (<see cref="QuietTime"/> without a change) – never in the middle of a save. Works on Windows, Linux and macOS.
/// </summary>
public sealed class SaveWatcher : IDisposable
{
    /// <summary>How long the folder must stay unchanged before <see cref="Changed"/> is raised.</summary>
    public static TimeSpan QuietTime { get; set; } = TimeSpan.FromSeconds(2);

    private readonly FileSystemWatcher _watcher;
    private readonly Timer _timer;
    private int _events;

    // The system reports changes on its own threads – possibly while Dispose runs. Then they are simply ignored.
    private volatile bool _disposed;

    /// <summary>Raised on a thread-pool thread after save files changed and the folder is quiet again.</summary>
    public event Action? Changed;

    public string Directory { get; }

    /// <exception cref="ArgumentException">The folder does not exist.</exception>
    public SaveWatcher(string directory)
    {
        Directory = directory;
        _timer = new Timer(_ => Fire(), null, Timeout.Infinite, Timeout.Infinite);
        _watcher = new FileSystemWatcher(directory)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
        };
        _watcher.Created += (_, e) => OnEvent(e.FullPath);
        _watcher.Changed += (_, e) => OnEvent(e.FullPath);
        _watcher.Deleted += (_, e) => OnEvent(e.FullPath);
        _watcher.Renamed += (_, e) => OnEvent(e.FullPath);
        // Too many changes at once (the buffer ran over): just look at everything again.
        _watcher.Error += (_, e) =>
        {
            Log.Debug("Watch", $"Watching {directory} reported an error - checking everything again", e.GetException());
            Kick();
        };
        _watcher.EnableRaisingEvents = true;
        Log.Debug("Watch", $"Watching {directory}");
    }

    private void OnEvent(string path)
    {
        // Save files and slot folders (a removed slot); our own temporary files (".sav.ksm-…") are ignored.
        var isSave = path.EndsWith(".sav", StringComparison.OrdinalIgnoreCase);
        var isSlotFolder = Path.GetFileName(path).StartsWith("slot_", StringComparison.OrdinalIgnoreCase) && !Path.HasExtension(path);
        if (isSave || isSlotFolder)
            Kick();
    }

    private void Kick()
    {
        if (_disposed)
            return;
        Interlocked.Increment(ref _events);
        try
        {
            _timer.Change(QuietTime, Timeout.InfiniteTimeSpan);
        }
        catch (ObjectDisposedException)
        {
            // Disposed between the check and here.
        }
    }

    private void Fire()
    {
        if (_disposed)
            return;
        var events = Interlocked.Exchange(ref _events, 0);
        Log.Debug("Watch", $"{events} change(s) in {Directory}");
        try
        {
            Changed?.Invoke();
        }
        catch (Exception ex)
        {
            Log.Warning("Watch", "Handling a change of the saves failed", ex);
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _watcher.EnableRaisingEvents = false;
        _watcher.Dispose();
        _timer.Dispose();
    }
}
