using System.Buffers.Binary;
using Kokiri_Save_Manager.Core.Logging;

namespace Kokiri_Save_Manager.Core.IO;

/// <summary>
/// Reads the application icon of a Windows executable (PE file) on any operating system, without Windows APIs:
/// walks the resource section to the first icon group, picks its largest image and returns it as a .ico file.
/// Returns <c>null</c> for anything else (Linux binaries, AppImages, damaged files, files without an icon).
/// </summary>
public static class ExeIcon
{
    private const int ResourceTypeIcon = 3;
    private const int ResourceTypeGroupIcon = 14;
    private const int MaxImageBytes = 4 * 1024 * 1024;

    public static byte[]? TryExtract(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return null;
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return Extract(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException)
        {
            Log.Debug("Instances", $"No icon read from {path}", e);
            return null;
        }
    }

    private static byte[]? Extract(FileStream file)
    {
        var dos = Read(file, 0, 64);
        if (dos[0] != 'M' || dos[1] != 'Z')
            return null;
        var pe = BinaryPrimitives.ReadInt32LittleEndian(dos.AsSpan(0x3C));
        var coff = Read(file, pe, 24);
        if (coff[0] != 'P' || coff[1] != 'E' || coff[2] != 0 || coff[3] != 0)
            return null;

        var sectionCount = BinaryPrimitives.ReadUInt16LittleEndian(coff.AsSpan(6));
        var optionalSize = BinaryPrimitives.ReadUInt16LittleEndian(coff.AsSpan(20));
        var optional = Read(file, pe + 24, optionalSize);
        var dataDirectories = BinaryPrimitives.ReadUInt16LittleEndian(optional) switch
        {
            0x10B => 96,   // PE32
            0x20B => 112,  // PE32+
            _ => throw new InvalidDataException(),
        };
        var resourceRva = BinaryPrimitives.ReadUInt32LittleEndian(optional.AsSpan(dataDirectories + 2 * 8));
        if (resourceRva == 0)
            return null;

        // Section table: needed to turn relative virtual addresses into file offsets.
        var sections = Read(file, pe + 24 + optionalSize, sectionCount * 40);
        long ToOffset(uint rva)
        {
            for (var i = 0; i < sectionCount; i++)
            {
                var s = sections.AsSpan(i * 40);
                var virtualSize = BinaryPrimitives.ReadUInt32LittleEndian(s[8..]);
                var virtualAddress = BinaryPrimitives.ReadUInt32LittleEndian(s[12..]);
                var rawSize = BinaryPrimitives.ReadUInt32LittleEndian(s[16..]);
                var rawPointer = BinaryPrimitives.ReadUInt32LittleEndian(s[20..]);
                if (rva >= virtualAddress && rva < virtualAddress + Math.Max(virtualSize, rawSize))
                    return rva - virtualAddress + rawPointer;
            }
            throw new InvalidDataException();
        }

        var root = ToOffset(resourceRva);

        // Resource directory: type -> name/id -> language -> data entry.
        List<(uint Id, uint Offset)> Entries(uint directory)
        {
            var header = Read(file, root + directory, 16);
            var count = BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(12)) + BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(14));
            if (count > 4096)
                throw new InvalidDataException();
            var data = Read(file, root + directory + 16, count * 8);
            return Enumerable.Range(0, count)
                .Select(i => (BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(i * 8)), BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(i * 8 + 4))))
                .ToList();
        }

        byte[] LeafData(uint entryOffset)
        {
            // Follow subdirectories (first language) until the data entry.
            while ((entryOffset & 0x80000000) != 0)
            {
                var children = Entries(entryOffset & 0x7FFFFFFF);
                if (children.Count == 0)
                    throw new InvalidDataException();
                entryOffset = children[0].Offset;
            }
            var entry = Read(file, root + entryOffset, 8);
            var size = BinaryPrimitives.ReadInt32LittleEndian(entry.AsSpan(4));
            if (size <= 0 || size > MaxImageBytes)
                throw new InvalidDataException();
            return Read(file, ToOffset(BinaryPrimitives.ReadUInt32LittleEndian(entry)), size);
        }

        var types = Entries(0);
        var groupType = types.FirstOrDefault(t => t.Id == ResourceTypeGroupIcon);
        var iconType = types.FirstOrDefault(t => t.Id == ResourceTypeIcon);
        if ((groupType.Offset & 0x80000000) == 0 || (iconType.Offset & 0x80000000) == 0)
            return null;

        var groups = Entries(groupType.Offset & 0x7FFFFFFF);
        if (groups.Count == 0)
            return null;
        var group = LeafData(groups[0].Offset);
        var imageCount = BinaryPrimitives.ReadUInt16LittleEndian(group.AsSpan(4));

        // Largest image (0 means 256), then the highest colour depth.
        var best = Enumerable.Range(0, imageCount)
            .Select(i => group.AsSpan(6 + i * 14, 14).ToArray())
            .OrderByDescending(e => e[0] == 0 ? 256 : e[0])
            .ThenByDescending(e => BinaryPrimitives.ReadUInt16LittleEndian(e.AsSpan(6)))
            .FirstOrDefault();
        if (best is null)
            return null;
        var iconId = BinaryPrimitives.ReadUInt16LittleEndian(best.AsSpan(12));
        var icon = Entries(iconType.Offset & 0x7FFFFFFF).FirstOrDefault(e => e.Id == iconId);
        if (icon.Offset == 0)
            return null;
        var image = LeafData(icon.Offset);

        // A .ico file with this one image: ICONDIR (6 bytes) + ICONDIRENTRY (16 bytes) + image.
        var ico = new byte[22 + image.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(ico.AsSpan(2), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(ico.AsSpan(4), 1);
        best.AsSpan(0, 8).CopyTo(ico.AsSpan(6));                       // width, height, colours, reserved, planes, bit count
        BinaryPrimitives.WriteInt32LittleEndian(ico.AsSpan(14), image.Length);
        BinaryPrimitives.WriteInt32LittleEndian(ico.AsSpan(18), 22);
        image.CopyTo(ico.AsSpan(22));
        return ico;
    }

    private static byte[] Read(FileStream file, long offset, int count)
    {
        if (offset < 0 || count < 0 || offset + count > file.Length)
            throw new InvalidDataException();
        var buffer = new byte[count];
        file.Seek(offset, SeekOrigin.Begin);
        file.ReadExactly(buffer);
        return buffer;
    }
}
