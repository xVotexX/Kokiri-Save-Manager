namespace Kokiri_Save_Manager.Core.Services;

/// <summary>
/// Platform-appropriate storage locations of Kokiri Save Manager itself:
/// Windows: %APPDATA%\KokiriSaveManager
/// Linux:   $XDG_CONFIG_HOME or ~/.config (config), $XDG_DATA_HOME or ~/.local/share (backups)
/// macOS:   ~/Library/Application Support/KokiriSaveManager
/// </summary>
public static class AppPaths
{
    public const string AppFolderName = "KokiriSaveManager";

    public static string ConfigDirectory { get; } = Resolve(isConfig: true);
    public static string DataDirectory { get; } = Resolve(isConfig: false);

    public static string ConfigFile => Path.Combine(ConfigDirectory, "config.json");
    public static string DefaultBackupDirectory => Path.Combine(DataDirectory, "Backups");
    public static string TempDirectory => Path.Combine(DataDirectory, "Temp");
    public static string LogDirectory => Path.Combine(DataDirectory, "Logs");

    private static string Resolve(bool isConfig)
    {
        if (OperatingSystem.IsWindows())
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppFolderName);

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsMacOS())
            return Path.Combine(home, "Library", "Application Support", AppFolderName);

        var xdg = Environment.GetEnvironmentVariable(isConfig ? "XDG_CONFIG_HOME" : "XDG_DATA_HOME");
        var baseDir = !string.IsNullOrWhiteSpace(xdg)
            ? xdg
            : isConfig ? Path.Combine(home, ".config") : Path.Combine(home, ".local", "share");
        return Path.Combine(baseDir, AppFolderName);
    }
}
