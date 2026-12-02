using System.Text.RegularExpressions;
using Kokiri_Save_Manager.Core.Models;
using Kokiri_Save_Manager.Core.Services;

namespace Kokiri_Save_Manager.Core.Saves;

/// <summary>What the manager shows about one save slot. Every value is optional: unreadable parts stay <c>null</c>.</summary>
public sealed record SlotInfo
{
    /// <summary>Local time of the machine when the slot was saved (<see cref="DateTimeKind.Unspecified"/>).</summary>
    public DateTime? SavedAt { get; init; }

    public bool IsAutoSave { get; init; }

    /// <summary>Current hearts / heart containers. Stored in quarters, already divided by 4 here.</summary>
    public double? Hearts { get; init; }
    public double? MaxHearts { get; init; }

    /// <summary>Kokiri's Emerald, Goron's Ruby, Zora's Sapphire (in this order); <c>null</c> if unreadable.</summary>
    public IReadOnlyList<bool>? SpiritualStonesCollected { get; init; }

    /// <summary>Forest, Fire, Water, Shadow, Spirit, Light (see <see cref="SaveKeys.Progress.Medallions"/>); <c>null</c> if unreadable.</summary>
    public IReadOnlyList<bool>? MedallionsCollected { get; init; }

    public int? Rupees { get; init; }

    /// <summary>Gold Skulltula tokens (0–100).</summary>
    public int? GoldSkulltulas { get; init; }

    /// <summary>Pieces of heart towards the next container (0–3).</summary>
    public int? HeartPieces { get; init; }

    /// <summary>Wallet capacity, e.g. 200.</summary>
    public int? RupeeLimit { get; init; }

    /// <summary>Raw area id, e.g. "KakarikoVillage".</summary>
    public string? LocationId { get; init; }

    /// <summary>"Child" or "Adult" when known.</summary>
    public string? Era { get; init; }

    public uint BuildId { get; init; }
    public bool IsKnownBuild { get; init; }
    public byte[]? ThumbnailJpeg { get; init; }

    /// <summary>"KakarikoVillage" → "Kakariko Village".</summary>
    public string? LocationName => LocationId is { Length: > 0 }
        ? Regex.Replace(LocationId, "(?<=[a-z0-9])(?=[A-Z])", " ")
        : null;
}

/// <summary>The files of one slot folder (<c>slot_00</c> … <c>slot_05</c>).</summary>
public sealed record SaveSlot(string Id, int Index, IReadOnlyList<SaveFileEntry> Files)
{
    public SaveFileEntry? Progress => Find("progress.sav");
    public SaveFileEntry? Caption => Find("caption.sav");

    /// <summary>A slot needs both files to be loadable by the game.</summary>
    public bool IsComplete => Progress is not null && Caption is not null;

    private SaveFileEntry? Find(string name) => Files.FirstOrDefault(f =>
        f.RelativePath.EndsWith("/" + name, StringComparison.OrdinalIgnoreCase));
}

/// <param name="Info">Null if neither file could be read.</param>
/// <param name="Error">Why <paramref name="Info"/> is missing.</param>
/// <param name="IsNewest">The slot the game continues with (most recently saved). Only set if there are several slots.</param>
public sealed record SlotSnapshot(SaveSlot Slot, SlotInfo? Info, string? Error, bool IsNewest);

/// <summary>An instance together with everything read from its save folder.</summary>
public sealed record InstanceSnapshot(GameInstance Instance, SaveScanResult Scan, IReadOnlyList<SlotSnapshot> Slots)
{
    public SlotSnapshot? Find(string slotId) => Slots.FirstOrDefault(s => s.Slot.Id.Equals(slotId, StringComparison.OrdinalIgnoreCase));
}
