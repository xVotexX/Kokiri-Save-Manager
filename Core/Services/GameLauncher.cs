using System.ComponentModel;
using System.Diagnostics;
using Kokiri_Save_Manager.Core.IO;
using Kokiri_Save_Manager.Core.Logging;

namespace Kokiri_Save_Manager.Core.Services;

public enum LaunchResult
{
    Started,
    AlreadyRunning,
}

/// <summary>Starts an instance's emulator / recompile from its executable.</summary>
public static class GameLauncher
{
    /// <summary>Starts the program unless it is already running (then nothing happens).</summary>
    /// <exception cref="FileNotFoundException">The executable does not exist.</exception>
    /// <exception cref="Win32Exception">The system refused to start it (e.g. missing execute permission).</exception>
    public static LaunchResult Start(string exePath)
    {
        // On macOS an ".app" bundle is resolved to the program inside it.
        var full = PlatformPaths.ResolveExecutable(exePath);
        if (!File.Exists(full))
            throw new FileNotFoundException("The program was not found.", full);
        if (ProcessGuard.IsRunning(full))
        {
            Log.Info("Launch", $"{Path.GetFileName(full)} is already running - not started again.");
            return LaunchResult.AlreadyRunning;
        }

        using var process = Process.Start(new ProcessStartInfo(full)
        {
            // Emulators and recompiles look for their data (portable user/ folder, assets) next to the program.
            WorkingDirectory = Path.GetDirectoryName(full)!,
            // Windows: lets the shell handle e.g. an elevation prompt. Elsewhere the file is executed directly.
            UseShellExecute = OperatingSystem.IsWindows(),
        });
        Log.Success("Launch", $"Started {full}");
        return LaunchResult.Started;
    }
}
