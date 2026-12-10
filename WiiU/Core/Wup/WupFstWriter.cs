using System.Buffers.Binary;

namespace WiiU.Core.Wup;

internal static class WupFstWriter
{
    private const int SectorSize = 0x8000;
    private const int HeaderSize = 0x20;
    private const int ClusterEntrySize = 0x20;
    private const int EntrySize = 0x10;
    private const uint OffsetFactor = 0x20;
    private const int FileOffsetShift = 5;
    private const uint FstClusterSectorGap = 2;
    private const uint HashedSectorsPerHashGroup = 64;
    private const uint HashedSectorsPerHashArea = 2;
    private const byte HashModeFst = 0;
    private const byte HashModeUnhashed = 1;
    private const byte HashModeHashed = 2;

    public static byte[] Build(WupFstLayout layout, IReadOnlyList<WupPackContent> contents)
    {
        int entryStart = HeaderSize + contents.Count * ClusterEntrySize;
        int nameStart = entryStart + layout.Entries.Count * EntrySize;
        int size = AlignUp(nameStart + layout.NameTable.Length, SectorSize);
        var data = new byte[size];
        Span<byte> span = data;

        "FST\0"u8.CopyTo(span);
        BinaryPrimitives.WriteUInt32BigEndian(span[0x04..], OffsetFactor);
        BinaryPrimitives.WriteUInt32BigEndian(span[0x08..], (uint)contents.Count);

        WriteClusters(span[HeaderSize..entryStart], contents);
        WriteEntries(span[entryStart..nameStart], layout.Entries);
        layout.NameTable.CopyTo(span[nameStart..]);

        return data;
    }

    private static void WriteClusters(Span<byte> span, IReadOnlyList<WupPackContent> contents)
    {
        uint offset = 0;

        for (int i = 0; i < contents.Count; i++)
        {
            WupPackContent content = contents[i];
            Span<byte> entry = span.Slice(i * ClusterEntrySize, ClusterEntrySize);
            uint sectors = content.IsFst ? 0 : (uint)(content.StoredSize / SectorSize);
            uint writtenSectors = sectors;
            byte hashMode = HashModeUnhashed;

            if (content.IsFst)
                hashMode = HashModeFst;
            else if (content.IsHashed)
            {
                long adjusted = (long)sectors - (sectors / HashedSectorsPerHashGroup + 1) * HashedSectorsPerHashArea;

                writtenSectors = adjusted < 0 ? 0 : (uint)adjusted;
                hashMode = HashModeHashed;
            }

            BinaryPrimitives.WriteUInt32BigEndian(entry, offset);
            BinaryPrimitives.WriteUInt32BigEndian(entry[0x04..], writtenSectors);
            BinaryPrimitives.WriteUInt64BigEndian(entry[0x08..], content.OwnerTitleId);
            BinaryPrimitives.WriteUInt32BigEndian(entry[0x10..], content.GroupId);
            entry[0x14] = hashMode;

            offset += content.IsFst ? sectors + FstClusterSectorGap : sectors;
        }
    }

    private static void WriteEntries(Span<byte> span, IReadOnlyList<WupFstNode> entries)
    {
        foreach (var node in entries)
        {
            Span<byte> entry = span.Slice(node.EntryIndex * EntrySize, EntrySize);

            if (node.Parent is null)
            {
                entry[0] = 0x01;
                BinaryPrimitives.WriteUInt32BigEndian(entry[0x08..], (uint)entries.Count);

                continue;
            }

            entry[0] = node.EntryType;
            entry[1] = (byte)(node.NameOffset >> 16);
            BinaryPrimitives.WriteUInt16BigEndian(entry[0x02..], (ushort)node.NameOffset);

            if (node.IsDirectory)
            {
                BinaryPrimitives.WriteUInt32BigEndian(entry[0x04..], (uint)node.Parent.EntryIndex);
                BinaryPrimitives.WriteUInt32BigEndian(entry[0x08..], (uint)node.NextIndex);
            }
            else
            {
                BinaryPrimitives.WriteUInt32BigEndian(entry[0x04..], (uint)(node.DataOffset >> FileOffsetShift));
                BinaryPrimitives.WriteUInt32BigEndian(entry[0x08..], (uint)node.Length);
            }

            BinaryPrimitives.WriteUInt16BigEndian(entry[0x0C..], node.Content!.EntryFlags);
            BinaryPrimitives.WriteUInt16BigEndian(entry[0x0E..], node.Content.Index);
        }
    }

    private static int AlignUp(int value, int alignment) => (value + alignment - 1) / alignment * alignment;
}