using System.Security.Cryptography;

namespace Kokiri_Save_Manager.Core.IO;

public static class PathUtil
{
    /// <summary>
    /// How paths are compared: Linux file systems tell "Save" and "save" apart, Windows and macOS (by default) do not.
    /// </summary>
    public static StringComparison Comparison =>
        OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    public static StringComparer Comparer =>
        OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;

    /// <summary>True if both point to the same place ("C:\Saves\" and "c:\saves" on Windows).</summary>
    public static bool PathsEqual(string? a, string? b)
    {
        if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b))
            return string.IsNullOrWhiteSpace(a) && string.IsNullOrWhiteSpace(b);
        return string.Equals(Normalize(a), Normalize(b), Comparison);
    }

    /// <summary>Full path without a trailing separator.</summary>
    public static string Normalize(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    // Deliberately cross-platform: replace characters forbidden on Windows even on Linux,
    // so backup folders can be copied between systems.
    private static readonly char[] InvalidNameChars =
        [.. "<>:\"/\\|?*", .. Path.GetInvalidFileNameChars()];

    public static string ToSafeFileName(string name)
    {
        var chars = name.Trim().Select(c => InvalidNameChars.Contains(c) || char.IsControl(c) ? '_' : c).ToArray();
        var result = new string(chars).Trim('.', ' ');
        return string.IsNullOrEmpty(result) ? "Instance" : result;
    }

    /// <summary>Turns a '/'-separated relative path into an absolute path below <paramref name="root"/>.</summary>
    public static string Combine(string root, string relativePath)
    {
        var rootFull = Path.GetFullPath(root);
        if (string.IsNullOrEmpty(relativePath))
            return Path.TrimEndingDirectorySeparator(rootFull);

        var full = Path.GetFullPath(Path.Combine(rootFull, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        if (!Path.EndsInDirectorySeparator(rootFull))
            rootFull += Path.DirectorySeparatorChar;
        // Guard against paths escaping the root (e.g. "../").
        if (!full.StartsWith(rootFull, StringComparison.Ordinal))
            throw new InvalidOperationException($"Path '{relativePath}' is outside of '{root}'.");
        return full;
    }

    public static async Task<string> ComputeSha256Async(string path, CancellationToken ct = default)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 81920, useAsync: true);
        var hash = await SHA256.HashDataAsync(stream, ct);
        return Convert.ToHexString(hash);
    }

    /// <summary>Copies a file and then verifies via SHA-256 that the copy is identical.</summary>
    public static async Task<string> CopyVerifiedAsync(string source, string destination, CancellationToken ct = default)
    {
        var sourceHash = await ComputeSha256Async(source, ct);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        File.Copy(source, destination, overwrite: true);
        File.SetLastWriteTimeUtc(destination, File.GetLastWriteTimeUtc(source));

        var destHash = await ComputeSha256Async(destination, ct);
        if (!string.Equals(sourceHash, destHash, StringComparison.Ordinal))
            throw new IOException($"Checksum mismatch after copying: {destination}");
        return sourceHash;
    }

    /// <summary>Deletes empty parent folders (e.g. after removing a slot), never <paramref name="stopAt"/> itself.</summary>
    public static void DeleteEmptyParents(string filePath, string stopAt)
    {
        var stop = Path.TrimEndingDirectorySeparator(Path.GetFullPath(stopAt));
        var dir = Path.GetDirectoryName(Path.GetFullPath(filePath));
        try
        {
            while (dir is not null && dir.Length > stop.Length && dir.StartsWith(stop, StringComparison.Ordinal)
                   && Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any())
            {
                Directory.Delete(dir);
                dir = Path.GetDirectoryName(dir);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
