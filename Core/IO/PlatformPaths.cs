using System.Text.RegularExpressions;

namespace Kokiri_Save_Manager.Core.IO;

/// <summary>
/// OS-dependent paths and example texts, so hints shown to the user match the current platform.
/// </summary>
public static partial class PlatformPaths
{
    public static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>Example text for the saves folder input.</summary>
    public static string SavesPathExample =>
        OperatingSystem.IsWindows() ? @"e.g. %APPDATA%\lichii\nand\user\save\… or C:\Games\Triforce\user\save\…"
        : "e.g. ~/.local/share/lichii/nand/user/save/… or ~/Games/Triforce/user/save/…";

    /// <summary>Example text for the executable input.</summary>
    public static string ExePathExample =>
        OperatingSystem.IsWindows() ? @"e.g. C:\Games\Triforce\Triforce.exe"
        : OperatingSystem.IsMacOS() ? "e.g. /Applications/Triforce.app"
        : "e.g. ~/Games/Triforce/Triforce.AppImage";

    /// <summary>
    /// Expands user input into a real path: "%APPDATA%\lichii" (every system), "$HOME/Games" or "${XDG_DATA_HOME}/lichii"
    /// (Linux, macOS) and "~/Games". Returns the input unchanged if there is nothing to expand.
    /// </summary>
    public static string ExpandUserPath(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return "";

        var path = Environment.ExpandEnvironmentVariables(input.Trim());
        if (!OperatingSystem.IsWindows())
            path = UnixVariable().Replace(path, m => Environment.GetEnvironmentVariable(m.Groups["name"].Value) ?? m.Value);
        if (path == "~")
            return Home;
        if (path.StartsWith("~/", StringComparison.Ordinal) || path.StartsWith(@"~\", StringComparison.Ordinal))
            return Path.Combine(Home, path[2..]);
        return path;
    }

    /// <summary>
    /// The file that actually runs for a program path. On macOS a program is usually an ".app" bundle – a folder –
    /// whose executable lies in Contents/MacOS; everywhere else the path itself.
    /// </summary>
    public static string ResolveExecutable(string? input)
    {
        var path = ExpandUserPath(input);
        if (path.Length == 0)
            return "";
        path = Path.GetFullPath(path);
        if (OperatingSystem.IsMacOS() && path.EndsWith(".app", StringComparison.OrdinalIgnoreCase) && Directory.Exists(path))
        {
            var macOs = Path.Combine(path, "Contents", "MacOS");
            var named = Path.Combine(macOs, Path.GetFileNameWithoutExtension(path));
            if (File.Exists(named))
                return named;
            if (Directory.Exists(macOs) && Directory.EnumerateFiles(macOs).FirstOrDefault() is { } first)
                return first;
        }
        return path;
    }

    /// <summary>True if <paramref name="input"/> leads to a program file (see <see cref="ResolveExecutable"/>).</summary>
    public static bool ExecutableExists(string? input) => File.Exists(ResolveExecutable(input));

    [GeneratedRegex(@"\$(?:\{(?<name>[A-Za-z_][A-Za-z0-9_]*)\}|(?<name>[A-Za-z_][A-Za-z0-9_]*))")]
    private static partial Regex UnixVariable();
}
