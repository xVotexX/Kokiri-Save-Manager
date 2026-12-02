using System.Text.RegularExpressions;
using Kokiri_Save_Manager.Core.IO;
using Kokiri_Save_Manager.Core.Models;
using Kokiri_Save_Manager.Core.Saves;
using Microsoft.Extensions.FileSystemGlobbing;
using Microsoft.Extensions.FileSystemGlobbing.Abstractions;

namespace Kokiri_Save_Manager.Core.Services;

/// <summary>A file in the save folder. <see cref="RelativePath"/> is relative to the save folder.</summary>
public sealed record SaveFileEntry(string RelativePath, string FullPath, long Size, DateTime LastWriteTimeUtc);

public enum SaveScanStatus
{
    Ok,
    FolderMissing,
}

public sealed record SaveScanResult(SaveScanStatus Status, string? SaveDirectory, IReadOnlyList<SaveFileEntry> Files)
{
    public bool IsOk => Status == SaveScanStatus.Ok;

    public string StatusMessage => Status == SaveScanStatus.FolderMissing ? "Saves folder not found." : "";
}

/// <summary>Reads the save files of an instance's saves folder.</summary>
public sealed class SaveFileLocator
{
    public const string StagingSuffix = ".kokiri-tmp";

    /// <summary>
    /// Files that make up an OoT Remake save (relative to the save folder):
    /// account.sav, option.sav and slot_XX/caption.sav + progress.sav.
    /// Anything else in the folder is ignored, in case the user picked a folder that also contains other files.
    /// </summary>
    public static readonly IReadOnlyList<string> SaveFilePatterns = ["*.sav", "slot_*/*.sav"];

    private static readonly Regex SlotPath = new(@"^(slot_(\d{2}))/", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Files that are not part of a slot (account.sav, option.sav).</summary>
    public static IReadOnlyList<SaveFileEntry> GetRootFiles(IEnumerable<SaveFileEntry> files) =>
        files.Where(f => !f.RelativePath.Contains('/')).ToList();

    /// <summary>Groups the files of a save folder into slots (<c>slot_00</c> … ), ordered by slot number.</summary>
    public static IReadOnlyList<SaveSlot> GroupSlots(IEnumerable<SaveFileEntry> files) => files
        .Select(f => (File: f, Match: SlotPath.Match(f.RelativePath)))
        .Where(x => x.Match.Success)
        .GroupBy(x => x.Match.Groups[1].Value.ToLowerInvariant())
        .Select(g => new SaveSlot(g.Key, int.Parse(g.First().Match.Groups[2].Value), g.Select(x => x.File).ToList()))
        .OrderBy(s => s.Index)
        .ToList();

    public SaveScanResult Scan(GameInstance instance) => Scan(instance.SavesPath);

    public SaveScanResult Scan(string savesPath)
    {
        var path = PlatformPaths.ExpandUserPath(savesPath);
        if (path.Length == 0 || !Directory.Exists(path))
            return new SaveScanResult(SaveScanStatus.FolderMissing, null, []);
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        return new SaveScanResult(SaveScanStatus.Ok, full, ListFiles(full));
    }

    /// <summary>All save files in the save folder (see <see cref="SaveFilePatterns"/>).</summary>
    public static IReadOnlyList<SaveFileEntry> ListFiles(string saveDirectory)
    {
        if (!Directory.Exists(saveDirectory))
            return [];

        var matcher = new Matcher(StringComparison.OrdinalIgnoreCase);
        matcher.AddIncludePatterns(SaveFilePatterns);
        matcher.AddExclude("**/*" + StagingSuffix);

        return matcher.Execute(new DirectoryInfoWrapper(new DirectoryInfo(saveDirectory))).Files
            .Select(f =>
            {
                var relative = f.Path.Replace('\\', '/');
                var full = PathUtil.Combine(saveDirectory, relative);
                var info = new FileInfo(full);
                return new SaveFileEntry(relative, full, info.Length, info.LastWriteTimeUtc);
            })
            .OrderBy(f => f.RelativePath, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
