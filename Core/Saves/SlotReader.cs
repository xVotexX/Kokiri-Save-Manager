using Kokiri_Save_Manager.Core.IO;
using Kokiri_Save_Manager.Core.Logging;
using Kokiri_Save_Manager.Core.Services;

namespace Kokiri_Save_Manager.Core.Saves;

/// <summary>Reads the display information of a slot from its <c>caption.sav</c> and <c>progress.sav</c>.</summary>
public sealed class SlotReader
{
    public (SlotInfo? Info, string? Error) Read(SaveSlot slot)
    {
        var (caption, captionError) = Load(slot.Caption);
        var (progress, progressError) = Load(slot.Progress);
        if (caption is null && progress is null)
            return (null, captionError ?? progressError ?? "The slot has no readable save files.");

        var reference = caption ?? progress!;
        var info = new SlotInfo
        {
            SavedAt = caption is null ? null : ReadSaveTime(caption),
            IsAutoSave = caption is not null && caption.TryGetBool(SaveKeys.Caption.IsAutoSave, out var auto) && auto,
            Hearts = ReadHearts(progress, caption, SaveKeys.Progress.Life, SaveKeys.Caption.Life),
            MaxHearts = ReadHearts(progress, caption, SaveKeys.Progress.MaxLife, SaveKeys.Caption.MaxLife),
            SpiritualStonesCollected = progress is null ? null : ReadFlags(progress, SaveKeys.Progress.SpiritualStones),
            MedallionsCollected = progress is null ? null : ReadFlags(progress, SaveKeys.Progress.Medallions),
            Rupees = ReadRupees(progress, caption),
            GoldSkulltulas = ReadCount(progress, SaveKeys.Progress.GoldSkulltulas, 100),
            HeartPieces = ReadCount(progress, SaveKeys.Progress.HeartPieces, 3),
            RupeeLimit = progress is not null && progress.TryGetInt(SaveKeys.Progress.RupeeLimit, out var limit) && limit > 0 ? limit : null,
            LocationId = ReadLocation(caption, progress),
            Era = ReadEra(caption, progress),
            BuildId = reference.BuildId,
            IsKnownBuild = reference.IsKnownBuild,
            ThumbnailJpeg = caption is null ? null : ReadThumbnail(caption),
        };
        CompareChildFlag(slot, progress, info.Era);
        return (info, null);
    }

    /// <summary>
    /// Candidate for a real "is child" field (name unknown): true in every child slot and false in every adult slot
    /// seen so far (17 slots, 2026-12). Not used for the tag yet – a mismatch is only written to the log, so the
    /// candidate can be confirmed or ruled out with more saves.
    /// </summary>
    private static void CompareChildFlag(SaveSlot slot, SaveContainer? progress, string? era)
    {
        if (era is null || progress is null || !progress.TryGetBool(SaveKeys.Progress.ChildFlagCandidate, out var isChild))
            return;
        if (isChild != (era == "Child"))
            Log.Debug("Saves", $"  {slot.Id}: candidate child flag 0x{SaveKeys.Progress.ChildFlagCandidate:X8} = {isChild}, but the slot was detected as {era}");
    }

    private static (SaveContainer? Container, string? Error) Load(SaveFileEntry? file)
    {
        if (file is null)
            return (null, "The slot is incomplete (progress.sav or caption.sav is missing).");
        try
        {
            return (SaveContainer.Parse(SafeFile.ReadAllBytes(file.FullPath)), null);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return (null, e.Message);
        }
    }

    /// <summary>Validated like the reference editor: all fields in range, otherwise there is no save time.</summary>
    private static DateTime? ReadSaveTime(SaveContainer c)
    {
        if (!c.TryGetInt(SaveKeys.Caption.Year, out var year) || !c.TryGetInt(SaveKeys.Caption.Month, out var month) ||
            !c.TryGetInt(SaveKeys.Caption.Day, out var day) || !c.TryGetInt(SaveKeys.Caption.Hour, out var hour) ||
            !c.TryGetInt(SaveKeys.Caption.Minute, out var minute))
            return null;

        // Older saves may lack the seconds field.
        var second = c.TryGetInt(SaveKeys.Caption.Second, out var s) ? s : 0;
        if (year is < 1980 or > 2107 || month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month) ||
            hour is < 0 or > 23 || minute is < 0 or > 59 || second is < 0 or > 59)
            return null;
        return new DateTime(year, month, day, hour, minute, second, DateTimeKind.Unspecified);
    }

    private static double? ReadHearts(SaveContainer? progress, SaveContainer? caption, uint progressKey, uint captionKey)
    {
        if (progress is not null && progress.TryGetInt(progressKey, out var p) && p >= 0)
            return p / 4.0;
        if (caption is not null && caption.TryGetInt(captionKey, out var c) && c >= 0)
            return c / 4.0;
        return null;
    }

    private static int? ReadRupees(SaveContainer? progress, SaveContainer? caption)
    {
        if (progress is not null && progress.TryGetInt(SaveKeys.Progress.CurrentRupee, out var p) && p >= 0)
            return p;
        if (caption is not null && caption.TryGetInt(SaveKeys.Caption.CurrentRupee, out var c) && c >= 0)
            return c;
        return null;
    }

    /// <summary>A counter in a sane range, otherwise <c>null</c>.</summary>
    private static int? ReadCount(SaveContainer? progress, uint key, int max) =>
        progress is not null && progress.TryGetInt(key, out var value) && value >= 0 && value <= max ? value : null;

    /// <summary>Owned flags of quest items (stones, medallions): stock &gt; 0. <c>null</c> if none of the keys exists.</summary>
    private static IReadOnlyList<bool>? ReadFlags(SaveContainer progress, uint[] keys)
    {
        var found = false;
        var collected = new bool[keys.Length];
        for (var i = 0; i < collected.Length; i++)
        {
            if (!progress.TryGetInt(keys[i], out var stock))
                continue;
            found = true;
            collected[i] = stock > 0;
        }
        return found ? collected : null;
    }

    private static string? ReadLocation(SaveContainer? caption, SaveContainer? progress)
    {
        if (caption is not null && caption.TryGetString64(SaveKeys.Caption.LocationName, out var name) && name.Length > 0)
            return name;
        if (progress is not null && progress.TryGetString64(SaveKeys.Progress.CurrentArea, out var area) && area.Length > 0)
            return area.Split('_')[0]; // "KakarikoVillage_Child" → "KakarikoVillage"
        return null;
    }

    private static string? ReadEra(SaveContainer? caption, SaveContainer? progress)
    {
        string? text = null;
        if (caption is not null && caption.TryGetString64(SaveKeys.Caption.ScenePath, out var path))
            text = path;
        if (string.IsNullOrEmpty(text) && progress is not null && progress.TryGetString64(SaveKeys.Progress.CurrentArea, out var area))
            text = area;
        // 1) Overworld scenes exist twice ("KokiriForest_Adult"); dungeons only once ("InsideJabuJabuBelly/InsideJabuJabuBelly").
        if (text is not null && text.EndsWith("_Child", StringComparison.Ordinal))
            return "Child";
        if (text is not null && text.EndsWith("_Adult", StringComparison.Ordinal))
            return "Adult";
        // 2) The equipped sword: the Kokiri Sword only fits the child, every other sword only the adult.
        if (progress is not null && SwordEra(progress, SaveKeys.Progress.EquipWeapon) is { } era)
            return era;
        // 3) The sword of the other era, read the other way round.
        if (progress is not null && SwordEra(progress, SaveKeys.Progress.AnotherEraEquipWeapon) is { } other)
            return other == "Child" ? "Adult" : "Child";
        // 4) Dungeons that can only be entered at one age.
        return text is null ? null : DungeonEra(text);
    }

    private static string? SwordEra(SaveContainer progress, uint key)
    {
        if (!progress.TryGetString64(key, out var weapon) || !weapon.Contains("Sword", StringComparison.OrdinalIgnoreCase))
            return null;
        return weapon.Contains("Kokiri", StringComparison.OrdinalIgnoreCase) ? "Child" : "Adult";
    }

    // Dungeons that can only be entered at one age. The Spirit Temple is visited at both ages, so it stays unknown.
    private static readonly string[] ChildDungeons = ["DekuTree", "Dodongo", "JabuJabu", "BottomOfTheWell", "BottomOfWell"];
    private static readonly string[] AdultDungeons = ["ForestTemple", "FireTemple", "WaterTemple", "ShadowTemple", "IceCavern",
        "GerudoTraining", "GanonCastle", "GanonsCastle", "GanonTower", "GanonsTower"];

    /// <summary>The age a dungeon scene implies – the scene name has no _Child / _Adult there.</summary>
    internal static string? DungeonEra(string scene) =>
        ChildDungeons.Any(d => scene.Contains(d, StringComparison.OrdinalIgnoreCase)) ? "Child"
        : AdultDungeons.Any(d => scene.Contains(d, StringComparison.OrdinalIgnoreCase)) ? "Adult"
        : null;

    private static byte[]? ReadThumbnail(SaveContainer caption)
    {
        if (!caption.TryGetBinary(SaveKeys.Caption.ScreenShot, out var blob))
            return null;
        var span = blob.Span;
        // Only accept real JPEG data (FF D8 FF).
        return span.Length > 3 && span[0] == 0xFF && span[1] == 0xD8 && span[2] == 0xFF ? span.ToArray() : null;
    }
}
