namespace Kokiri_Save_Manager.Core.IO;

/// <summary>Reading files that another program (the game/emulator) may be writing at the same time.</summary>
public static class SafeFile
{
    /// <summary>Sanity limit for a single save file (the real ones are at most ~130 KB).</summary>
    public const long MaxSaveFileBytes = 2 * 1024 * 1024;

    /// <summary>
    /// Reads a whole file without blocking the writer (shared access) and fails if the file
    /// changed while it was being read, so a half-written save is never interpreted.
    /// </summary>
    /// <exception cref="IOException">Too large, truncated, or changed during the read.</exception>
    public static byte[] ReadAllBytes(string path, long maxBytes = MaxSaveFileBytes)
    {
        var before = new FileInfo(path);
        if (!before.Exists)
            throw new FileNotFoundException("File not found.", path);
        if (before.Length > maxBytes)
            throw new IOException($"{before.Name} is unexpectedly large ({before.Length:N0} bytes).");

        var beforeWrite = before.LastWriteTimeUtc;
        var beforeLength = before.Length;

        byte[] data;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            data = new byte[stream.Length];
            stream.ReadExactly(data);
        }

        var after = new FileInfo(path);
        if (after.Length != beforeLength || after.LastWriteTimeUtc != beforeWrite || data.Length != beforeLength)
            throw new IOException($"{before.Name} changed while it was being read. Close the game or emulator and try again.");
        return data;
    }
}
