namespace Kokiri_Save_Manager.Core.Models;

/// <summary>
/// Written as <c>backup.json</c> into every backup folder. Contains everything needed
/// to verify or restore a backup later.
/// Backed-up files are stored relative to the save folder (account.sav, slot_00/...).
/// </summary>
public sealed class BackupManifest
{
    public const string FileName = "backup.json";

    public int Version { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; }
    public string Reason { get; set; } = "";
    public Guid InstanceId { get; set; }
    public string InstanceName { get; set; } = "";
    public string Tag { get; set; } = "";

    /// <summary>The instance's save folder at the time of the backup.</summary>
    public string SavesPath { get; set; } = "";

    /// <summary>Slots contained in this backup (e.g. "slot_00").</summary>
    public List<string> Slots { get; set; } = [];

    public List<BackupFileEntry> Files { get; set; } = [];
}

public sealed class BackupFileEntry
{
    /// <summary>Path relative to the save folder ('/' as separator).</summary>
    public string RelativePath { get; set; } = "";
    public long Size { get; set; }
    public DateTime LastWriteTimeUtc { get; set; }
    public string Sha256 { get; set; } = "";
}
