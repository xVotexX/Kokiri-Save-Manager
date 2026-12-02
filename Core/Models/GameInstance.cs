using System.Text.Json.Serialization;

namespace Kokiri_Save_Manager.Core.Models;

/// <summary>What kind of program an instance belongs to. Only used for display.</summary>
public enum InstanceTag
{
    Emulator,
    Recompile,
    Custom,
}

/// <summary>
/// A user-created instance: a folder with Ocarina of Time Remake saves, optionally the program that writes them.
/// </summary>
public sealed record GameInstance
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Name { get; init; }

    [JsonConverter(typeof(JsonStringEnumConverter<InstanceTag>))]
    public InstanceTag Tag { get; init; } = InstanceTag.Emulator;

    /// <summary>The user's own tag text when <see cref="Tag"/> is <see cref="InstanceTag.Custom"/>.</summary>
    public string? CustomTag { get; init; }

    /// <summary>Folder that directly contains the save files (account.sav, option.sav, slot_XX/).</summary>
    public required string SavesPath { get; init; }

    /// <summary>Optional: executable of the emulator or recompile (used for its icon and the "still running" check).</summary>
    public string? ExePath { get; init; }

    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.Now;

    [JsonIgnore]
    public string TagLabel => Tag switch
    {
        InstanceTag.Emulator => "Emulator",
        InstanceTag.Recompile => "Recompile",
        _ => string.IsNullOrWhiteSpace(CustomTag) ? "Custom" : CustomTag.Trim(),
    };
}
