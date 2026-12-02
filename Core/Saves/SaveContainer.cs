using System.Buffers.Binary;
using System.Text;

namespace Kokiri_Save_Manager.Core.Saves;

/// <summary>Data type of a table section (the section number in the table). Only the types the reader uses are listed.</summary>
public enum SaveFieldType
{
    Bool = 0,
    Int = 2,
    Float = 4,
    String64 = 16,
    Binary = 18,
}

/// <summary>
/// Read-only view of a Switch 2 OoT remake <c>.sav</c> file: a 0x28 byte header, a table of
/// (key, value) entries split into typed sections, and a data pool the pointer values refer to.
/// All reads are bounds-checked; malformed data yields <c>false</c>, never an exception.
/// </summary>
public sealed class SaveContainer
{
    public const uint Magic = 0x01020304;

    /// <summary>The only game build whose field layout has been verified.</summary>
    public const uint KnownBuildId = 0x002D80EB;

    private const int HeaderSize = 0x28;
    private const int EntrySize = 8;

    private readonly byte[] _data;
    private readonly Dictionary<uint, (int Section, int ValueOffset)> _entries = [];

    private SaveContainer(byte[] data, uint buildId, int tableEnd)
    {
        _data = data;
        BuildId = buildId;
        TableEnd = tableEnd;
    }

    /// <summary>Game build/version id from the header (same in every file of a save).</summary>
    public uint BuildId { get; }

    public bool IsKnownBuild => BuildId == KnownBuildId;

    /// <summary>Offset where the table ends and the data pool begins.</summary>
    public int TableEnd { get; }

    /// <exception cref="InvalidDataException">The data is not a valid save container.</exception>
    public static SaveContainer Parse(byte[] data)
    {
        if (data.Length < HeaderSize)
            throw new InvalidDataException("The file is too small to be a save file.");
        if (BinaryPrimitives.ReadUInt32LittleEndian(data) != Magic)
            throw new InvalidDataException("The file is not a save file (wrong header).");

        var buildId = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(4));
        var tableEnd = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(8));
        if (tableEnd < HeaderSize || tableEnd > data.Length || (tableEnd - HeaderSize) % EntrySize != 0)
            throw new InvalidDataException("The save file has an unexpected layout.");

        var container = new SaveContainer(data, buildId, (int)tableEnd);
        var section = 0;
        for (var offset = HeaderSize; offset < container.TableEnd; offset += EntrySize)
        {
            var key = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset));
            if (key == 0)
            {
                // Section marker: the value is the section number.
                section = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset + 4));
                continue;
            }
            container._entries.TryAdd(key, (section, offset + 4));
        }
        return container;
    }

    public bool Contains(uint key) => _entries.ContainsKey(key);

    public bool TryGetBool(uint key, out bool value)
    {
        value = false;
        if (!TryGetInline(key, SaveFieldType.Bool, out var raw) || raw > 1)
            return false;
        value = raw == 1;
        return true;
    }

    public bool TryGetInt(uint key, out int value)
    {
        value = 0;
        if (!TryGetInline(key, SaveFieldType.Int, out var raw))
            return false;
        value = unchecked((int)raw);
        return true;
    }

    public bool TryGetFloat(uint key, out float value)
    {
        value = 0;
        if (!TryGetInline(key, SaveFieldType.Float, out var raw))
            return false;
        value = BitConverter.UInt32BitsToSingle(raw);
        return true;
    }

    /// <summary>Reads a 64-byte NUL-padded UTF-8 string.</summary>
    public bool TryGetString64(uint key, out string value)
    {
        value = "";
        if (!TryGetPointer(key, SaveFieldType.String64, 64, out var offset))
            return false;
        var raw = _data.AsSpan(offset, 64);
        var nul = raw.IndexOf((byte)0);
        value = Encoding.UTF8.GetString(nul < 0 ? raw : raw[..nul]);
        return true;
    }

    /// <summary>Reads a length-prefixed binary block (u32 size + bytes).</summary>
    public bool TryGetBinary(uint key, out ReadOnlyMemory<byte> value)
    {
        value = default;
        if (!TryGetPointer(key, SaveFieldType.Binary, 4, out var offset))
            return false;
        var size = BinaryPrimitives.ReadUInt32LittleEndian(_data.AsSpan(offset));
        if (size > _data.Length - offset - 4)
            return false;
        value = new ReadOnlyMemory<byte>(_data, offset + 4, (int)size);
        return true;
    }

    private bool TryGetInline(uint key, SaveFieldType type, out uint raw)
    {
        raw = 0;
        if (!_entries.TryGetValue(key, out var entry) || entry.Section != (int)type)
            return false;
        raw = BinaryPrimitives.ReadUInt32LittleEndian(_data.AsSpan(entry.ValueOffset));
        return true;
    }

    private bool TryGetPointer(uint key, SaveFieldType type, int length, out int offset)
    {
        offset = 0;
        if (!TryGetInline(key, type, out var pointer))
            return false;
        // The target must lie in the data pool (behind the table) and inside the file.
        if (pointer < TableEnd || pointer > _data.Length - length)
            return false;
        offset = (int)pointer;
        return true;
    }
}
