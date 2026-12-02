using System.ComponentModel;
using System.Diagnostics;
using Kokiri_Save_Manager.Core.IO;
using Kokiri_Save_Manager.Core.Logging;

namespace Kokiri_Save_Manager.Core.Services;

/// <summary>Detects whether an instance's program is running (it could overwrite saves again, or should not be started twice).</summary>
public static class ProcessGuard
{
    /// <summary>
    /// True if <paramref name="exePath"/> is running. Processes are matched by their full path, so two
    /// installations with the same file name (Lichii and Fritchii are both lichii.exe) are kept apart.
    /// If a process's path cannot be read (e.g. it runs elevated), a matching name counts as running.
    /// False if unknown.
    /// </summary>
    public static bool IsRunning(string? exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath))
            return false;
        var fullPath = PlatformPaths.ResolveExecutable(exePath);
        var name = Path.GetFileNameWithoutExtension(fullPath);
        try
        {
            var processes = Process.GetProcessesByName(name);
            try
            {
                var found = processes.Select(p => (p.Id, Path: TryGetPath(p))).ToList();
                var running = found.Any(p => SamePath(p.Path, fullPath));
                Log.Debug("Process", $"Is {fullPath} running? {(running ? "yes" : "no")} - " +
                                     (found.Count == 0 ? $"no process named {name}"
                                         : string.Join("; ", found.Select(p => $"pid {p.Id}: {p.Path ?? "path not readable (counts as a match)"}"))));
                return running;
            }
            finally
            {
                foreach (var p in processes)
                    p.Dispose();
            }
        }
        catch (Exception e) when (e is InvalidOperationException or PlatformNotSupportedException)
        {
            Log.Debug("Process", $"The process list is not available, {fullPath} counts as not running", e);
            return false; // Process list unavailable (e.g. sandbox) – no warning possible then.
        }
    }

    private static string? TryGetPath(Process process)
    {
        try
        {
            return process.MainModule?.FileName;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or NotSupportedException)
        {
            Log.Debug("Process", $"Path of process {process.Id} not readable: {e.Message}");
            return null;
        }
    }

    /// <summary>An unreadable path (<c>null</c>) is treated as a match – better one warning too many.</summary>
    private static bool SamePath(string? processPath, string exePath) =>
        processPath is null || PathUtil.PathsEqual(processPath, exePath);
}
