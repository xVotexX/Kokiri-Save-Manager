using System.Globalization;
using System.Reflection;

namespace Kokiri_Save_Manager.Core;

/// <summary>Version information of the running program (from the project's VersionPrefix / VersionSuffix).</summary>
public static class AppInfo
{
    /// <summary>E.g. "0.1.0-beta" (build metadata after '+' removed).</summary>
    public static string Version { get; } = ReadVersion();

    /// <summary>E.g. "v0.1.0 Beta" for the header badge.</summary>
    public static string DisplayVersion
    {
        get
        {
            var parts = Version.Split('-', 2);
            var label = parts.Length > 1 ? " " + CultureInfo.InvariantCulture.TextInfo.ToTitleCase(parts[1].Replace('.', ' ')) : "";
            return $"v{parts[0]}{label}";
        }
    }

    private static string ReadVersion()
    {
        var assembly = typeof(AppInfo).Assembly;
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(informational))
            return informational.Split('+')[0];
        return assembly.GetName().Version?.ToString(3) ?? "0.0.0";
    }
}
