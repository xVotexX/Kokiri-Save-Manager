using Kokiri_Save_Manager.Core.Logging;
using Kokiri_Save_Manager.Core.Models;
using Kokiri_Save_Manager.Core.Saves;

namespace Kokiri_Save_Manager.Core.Services;

/// <summary>Scans an instance's save folder and reads the information of every slot.</summary>
public sealed class InstanceInspector(SaveFileLocator locator, SlotReader reader)
{
    public InstanceSnapshot Inspect(GameInstance instance)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var scan = locator.Scan(instance);
        var slots = SaveFileLocator.GroupSlots(scan.Files)
            .Select(slot =>
            {
                var (info, error) = reader.Read(slot);
                return (slot, info, error);
            })
            .ToList();

        Log.Debug("Saves", $"Read \"{instance.Name}\" from {scan.SaveDirectory ?? instance.SavesPath}: " +
                           (scan.IsOk ? $"{scan.Files.Count} file(s), {slots.Count} slot(s)" : scan.StatusMessage) +
                           $", {watch.ElapsedMilliseconds} ms");
        foreach (var (slot, info, error) in slots)
            Log.Debug("Saves", $"  {slot.Id}: " + (info is null ? $"not readable - {error}" : Describe(info)));

        var newest = FindNewest(slots.Select(s => (s.slot, s.info?.SavedAt)));
        var snapshots = slots
            .Select(s => new SlotSnapshot(s.slot, s.info, s.error, IsNewest: slots.Count > 1 && s.slot.Id == newest?.Id))
            .ToList();
        return new InstanceSnapshot(instance, scan, snapshots);
    }

    /// <summary>One debug line per slot, e.g. "build 2982123 (verified), saved 2026-11-30 21:04:11, autosave, ...".</summary>
    private static string Describe(SlotInfo info) => string.Join(", ", new[]
    {
        $"build {info.BuildId} ({(info.IsKnownBuild ? "verified" : "not verified")})",
        info.SavedAt is { } saved ? $"saved {saved:yyyy-MM-dd HH:mm:ss}" : "save time unknown",
        info.IsAutoSave ? "autosave" : "manual save",
        info.LocationId is { } location ? $"location {location}" : null,
        info.Era is { } era ? era.ToLowerInvariant() : null,
        info.MaxHearts is { } max ? $"hearts {info.Hearts}/{max}" : null,
        info.Rupees is { } rupees ? $"rupees {rupees}" : null,
        info.GoldSkulltulas is { } skulltulas ? $"skulltulas {skulltulas}" : null,
        info.ThumbnailJpeg is { } jpeg ? $"screenshot {jpeg.Length} bytes" : "no screenshot",
    }.Where(s => s is not null));

    /// <summary>
    /// The slot the game continues with: the most recently saved one by in-game save time.
    /// Slots without a valid save time rank last, ties go to the lower slot number.
    /// Returns <c>null</c> if no slot has a valid save time.
    /// </summary>
    public static SaveSlot? FindNewest(IEnumerable<(SaveSlot Slot, DateTime? SavedAt)> slots) => slots
        .Where(s => s.SavedAt.HasValue)
        .OrderByDescending(s => s.SavedAt)
        .ThenBy(s => s.Slot.Index)
        .Select(s => s.Slot)
        .FirstOrDefault();
}
