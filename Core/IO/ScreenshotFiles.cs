using System.Security.Cryptography;
using Kokiri_Save_Manager.Core.Logging;
using Kokiri_Save_Manager.Core.Services;

namespace Kokiri_Save_Manager.Core.IO;

/// <summary>
/// Writes a slot's screenshot (the original JPEG from caption.sav) to a temporary file, so it can be opened with
/// the system's default image viewer.
/// Cleanup: files are named by slot, save time and content hash, so opening the same screenshot again reuses the
/// file. Files not used for a day are deleted – when the app starts and whenever a screenshot is opened – and
/// at most <see cref="MaxFiles"/> are kept (the oldest go first). Files still open in a viewer are skipped and
/// removed next time.
/// </summary>
public static class ScreenshotFiles
{
    private static readonly TimeSpan KeepFor = TimeSpan.FromDays(1);
    public const int MaxFiles = 100;

    public static string Directory => Path.Combine(AppPaths.TempDirectory, "Screenshots");

    public static string Write(byte[] jpeg, string slotId, DateTime? savedAt)
    {
        System.IO.Directory.CreateDirectory(Directory);
        CleanUp();

        // The content hash keeps screenshots of different instances apart and reuses identical ones.
        var hash = Convert.ToHexStringLower(SHA256.HashData(jpeg))[..8];
        var time = savedAt is { } t ? "_" + t.ToString("yyyy-MM-dd_HH-mm-ss") : "";
        var path = Path.Combine(Directory, $"{PathUtil.ToSafeFileName(slotId)}{time}_{hash}.jpg");
        if (!File.Exists(path))
            File.WriteAllBytes(path, jpeg);
        else
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow); // still in use – don't clean it up yet
        return path;
    }

    /// <summary>Deletes screenshots older than a day and the oldest beyond <see cref="MaxFiles"/>. Returns the number deleted.</summary>
    public static int CleanUp()
    {
        if (!System.IO.Directory.Exists(Directory))
            return 0;
        var deleted = 0;
        var files = new DirectoryInfo(Directory).EnumerateFiles("*.jpg").OrderByDescending(f => f.LastWriteTimeUtc).ToList();
        for (var i = 0; i < files.Count; i++)
        {
            if (i < MaxFiles && DateTime.UtcNow - files[i].LastWriteTimeUtc <= KeepFor)
                continue;
            try
            {
                files[i].Delete();
                deleted++;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Probably still open in a viewer – try again next time.
                Log.Debug("Screenshots", $"Not removed (probably still open): {files[i].FullName}", e);
            }
        }
        if (deleted > 0)
            Log.Info("Screenshots", $"Removed {deleted} old temporary screenshot(s).");
        return deleted;
    }
}
