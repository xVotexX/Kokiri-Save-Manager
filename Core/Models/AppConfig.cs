namespace Kokiri_Save_Manager.Core.Models;

public sealed class AppConfig
{
    public const int CurrentVersion = 1;

    public int Version { get; set; } = CurrentVersion;

    /// <summary>Optional custom backup folder. <c>null</c> = default location.</summary>
    public string? BackupDirectory { get; set; }

    /// <summary>"System", "Light" or "Dark".</summary>
    public string Theme { get; set; } = "System";

    /// <summary>Back up all saves of an instance right after it was added.</summary>
    public bool AutoBackupNewInstances { get; set; } = true;

    /// <summary>Transfers / loading backups are blocked while the target's program runs (otherwise only a warning).</summary>
    public bool BlockWhileRunning { get; set; } = true;

    /// <summary>The forest scenery in the main window's header (off: a plain, lower header).</summary>
    public bool ShowHeaderScenery { get; set; } = true;

    /// <summary>"Relative" (e.g. "2 hours ago"), "System" (regional format) or "Iso" (2026-11-18 21:04).</summary>
    public string DateFormat { get; set; } = "Relative";

    /// <summary>Slot cards without the large screenshot.</summary>
    public bool CompactTiles { get; set; }

    /// <summary>In the compact view: show a small screenshot in each card.</summary>
    public bool ShowPreviews { get; set; } = true;

    /// <summary>Back up a slot when the game saved it: "Off", "AutoSaves", "ManualSaves" (default) or "All".</summary>
    public string AutoBackupNewSaves { get; set; } = "ManualSaves";

    /// <summary>Automatic backup check at every start: "Off", "Newest" (newest backup of each instance) or "All" (default).</summary>
    public string BackupCheck { get; set; } = "All";

    /// <summary>How many days log files are kept (7, 14, 30, 90); 0 = never deleted.</summary>
    public int LogKeepDays { get; set; } = 14;

    /// <summary>Filter and sort of the slot tiles in the main window.</summary>
    public SlotViewSettings SlotView { get; set; } = new();

    public List<GameInstance> Instances { get; set; } = [];
}

public sealed class SlotViewSettings
{
    public bool ShowAutosaves { get; set; } = true;
    public bool ShowManualSaves { get; set; } = true;
    public bool ShowChild { get; set; } = true;
    public bool ShowAdult { get; set; } = true;

    /// <summary>"BySlot", "NewestFirst" or "OldestFirst".</summary>
    public string Sort { get; set; } = "BySlot";
}

/// <summary>Which new saves are backed up automatically.</summary>
public enum NewSaveBackupMode
{
    Off,
    AutoSaves,
    ManualSaves,
    All,
}

public enum BackupCheckMode
{
    Off,
    Newest,
    All,
}