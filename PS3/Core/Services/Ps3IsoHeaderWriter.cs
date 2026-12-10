using PS3.Core.Models;
using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace PS3.Core.Services;

public static class Ps3IsoHeaderWriter
{
    private const string VolumeName = "PS3VOLUME";
    private const string PlayStationMagic = "PlayStation3";
    private const int PlayStationMagicOffset = 0x800;
    private const int TitleIdOffset = 0x810;
    private const int TitleIdFieldLength = 0x20;
    private const int TitleIdCopyLength = 10;
    private const int RandomAreaOffset = 0x840;
    private const int RandomAreaLength = 0x1B0;
    private const int RandomTailOffset = 0x9F0;
    private const int RandomTailLength = 0x10;
    private const int SystemAreaLength = 16 * Ps3IsoRecords.SectorSize;
    private const int PrimaryDescriptorSector = 16;
    private const int JolietDescriptorSector = 17;
    private const int TerminatorSector = 18;
    private const string EmptyDate = "0000000000000000";

    public static bool IsUsableSystemArea(byte[]? systemArea) => systemArea is not null && systemArea.Length >= PlayStationMagicOffset + PlayStationMagic.Length && systemArea.AsSpan(PlayStationMagicOffset, PlayStationMagic.Length).SequenceEqual("PlayStation3"u8);

    public static byte[] Write(Ps3IsoLayout layout, string titleId, DateTime creationUtc) => Write(layout, titleId, null, creationUtc);

    public static byte[] Write(Ps3IsoLayout layout, string titleId, byte[]? systemArea, DateTime creationUtc)
    {
        var data = new byte[checked(layout.DataStartLba * Ps3IsoRecords.SectorSize)];

        WriteSystemArea(data, layout, titleId, systemArea);
        WriteDescriptor(Sector(data, PrimaryDescriptorSector), layout, false, creationUtc);
        WriteDescriptor(Sector(data, JolietDescriptorSector), layout, true, creationUtc);
        WriteTerminator(Sector(data, TerminatorSector));

        foreach (bool joliet in new[] { false, true })
        {
            WritePathTable(data.AsSpan((int)(layout.LPathLbaOf(joliet) * Ps3IsoRecords.SectorSize)), layout.DirectoriesOf(joliet), joliet, false);
            WritePathTable(data.AsSpan((int)(layout.MPathLbaOf(joliet) * Ps3IsoRecords.SectorSize)), layout.DirectoriesOf(joliet), joliet, true);

            foreach (var directory in layout.DirectoriesOf(joliet))
                WriteDirectory(data, directory, joliet);
        }

        return data;
    }

    private static Span<byte> Sector(byte[] data, int sector) => data.AsSpan(sector * Ps3IsoRecords.SectorSize, Ps3IsoRecords.SectorSize);

    private static void WriteSystemArea(byte[] data, Ps3IsoLayout layout, string titleId, byte[]? systemArea)
    {
        if (systemArea is not null && IsUsableSystemArea(systemArea))
        {
            systemArea.AsSpan(0, Math.Min(systemArea.Length, SystemAreaLength)).CopyTo(data);
            WriteRegionTable(data, layout);
            return;
        }

        WriteRegionTable(data, layout);

        Encoding.ASCII.GetBytes(PlayStationMagic).CopyTo(data, PlayStationMagicOffset);
        data.AsSpan(TitleIdOffset, TitleIdFieldLength).Fill(0x20);

        var id = Encoding.ASCII.GetBytes(titleId);
        int copy = Math.Min(id.Length, TitleIdCopyLength);

        id.AsSpan(0, copy).CopyTo(data.AsSpan(TitleIdOffset));

        if (copy < TitleIdCopyLength)
            data[TitleIdOffset + copy] = 0;

        RandomNumberGenerator.Fill(data.AsSpan(RandomAreaOffset, RandomAreaLength));
        RandomNumberGenerator.Fill(data.AsSpan(RandomTailOffset, RandomTailLength));
    }

    private static void WriteRegionTable(byte[] data, Ps3IsoLayout layout)
    {
        var sector = Sector(data, 0);

        sector.Clear();
        BinaryPrimitives.WriteUInt32BigEndian(sector, 1);
        BinaryPrimitives.WriteUInt32BigEndian(sector[8..], 0);
        BinaryPrimitives.WriteUInt32BigEndian(sector[12..], (uint)(layout.TotalSectors - 1));
    }

    private static void WriteDescriptor(Span<byte> sector, Ps3IsoLayout layout, bool joliet, DateTime creationUtc)
    {
        sector[0] = (byte)(joliet ? 2 : 1);

        "CD001"u8.CopyTo(sector[1..]);

        sector[6] = 1;

        if (joliet)
        {
            sector[88] = 0x25;
            sector[89] = 0x2F;
            sector[90] = 0x40;

            var volume = Encoding.BigEndianUnicode.GetBytes(VolumeName);

            volume.CopyTo(sector[40..]);
            volume.CopyTo(sector[190..]);
        }
        else
        {
            sector.Slice(8, 32).Fill(0x20);
            sector.Slice(40, 32).Fill(0x20);
            sector.Slice(190, 128 * 4).Fill(0x20);
            sector.Slice(702, 37 * 3).Fill(0x20);

            var volume = Encoding.ASCII.GetBytes(VolumeName);

            volume.CopyTo(sector[40..]);
            volume.CopyTo(sector[190..]);
        }

        Ps3IsoRecords.WriteBoth32(sector[80..], (uint)layout.TotalSectors);
        Ps3IsoRecords.WriteBoth16(sector[120..], 1);
        Ps3IsoRecords.WriteBoth16(sector[124..], 1);
        Ps3IsoRecords.WriteBoth16(sector[128..], Ps3IsoRecords.SectorSize);
        Ps3IsoRecords.WriteBoth32(sector[132..], (uint)layout.PathTableSizeOf(joliet));
        BinaryPrimitives.WriteUInt32LittleEndian(sector[140..], (uint)layout.LPathLbaOf(joliet));
        BinaryPrimitives.WriteUInt32BigEndian(sector[148..], (uint)layout.MPathLbaOf(joliet));

        var root = layout.Root;

        Ps3IsoRecords.WriteDescriptorRoot(sector[156..], root.LbaOf(joliet), (uint)(root.SectorsOf(joliet) * Ps3IsoRecords.SectorSize), root.Modified);

        string created = creationUtc.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + "00";

        Encoding.ASCII.GetBytes(created).CopyTo(sector[813..]);
        Encoding.ASCII.GetBytes(EmptyDate).CopyTo(sector[830..]);
        Encoding.ASCII.GetBytes(EmptyDate).CopyTo(sector[847..]);
        Encoding.ASCII.GetBytes(EmptyDate).CopyTo(sector[864..]);

        sector[881] = 1;
    }

    private static void WriteTerminator(Span<byte> sector)
    {
        sector[0] = 255;

        "CD001"u8.CopyTo(sector[1..]);

        sector[6] = 1;
    }

    private static void WritePathTable(Span<byte> destination, IReadOnlyList<Ps3IsoNode> directories, bool joliet, bool bigEndian)
    {
        int position = 0;

        for (int i = 0; i < directories.Count; i++)
        {
            var directory = directories[i];
            byte[] id = i == 0 ? [0] : directory.IdOf(joliet);
            ushort parent = i == 0 ? (ushort)1 : (ushort)directory.Parent!.NumberOf(joliet);
            var record = destination[position..];

            record[0] = (byte)id.Length;
            record[1] = 0;

            if (bigEndian)
            {
                BinaryPrimitives.WriteUInt32BigEndian(record[2..], (uint)directory.LbaOf(joliet));
                BinaryPrimitives.WriteUInt16BigEndian(record[6..], parent);
            }
            else
            {
                BinaryPrimitives.WriteUInt32LittleEndian(record[2..], (uint)directory.LbaOf(joliet));
                BinaryPrimitives.WriteUInt16LittleEndian(record[6..], parent);
            }

            id.CopyTo(record[8..]);

            position += 8 + id.Length + (id.Length & 1);
        }
    }

    private static void WriteDirectory(byte[] data, Ps3IsoNode directory, bool joliet)
    {
        var parent = directory.Parent ?? directory;
        var span = data.AsSpan((int)(directory.LbaOf(joliet) * Ps3IsoRecords.SectorSize), directory.SectorsOf(joliet) * Ps3IsoRecords.SectorSize);
        int position = Ps3IsoRecords.WriteRecord(span, directory.LbaOf(joliet), (uint)span.Length, directory.Modified, Ps3IsoRecords.DirectoryFlag, [0]);

        position += Ps3IsoRecords.WriteRecord(span[position..], parent.LbaOf(joliet), (uint)(parent.SectorsOf(joliet) * Ps3IsoRecords.SectorSize), parent.Modified, Ps3IsoRecords.DirectoryFlag, [1]);

        foreach (var child in Ps3IsoRecords.Ordered(directory))
        {
            var id = child.IdOf(joliet);
            int length = Ps3IsoRecords.RecordLength(id.Length);

            if (child.IsDirectory)
            {
                position = Ps3IsoRecords.Fit(position, length);
                position += Ps3IsoRecords.WriteRecord(span[position..], child.LbaOf(joliet), (uint)(child.SectorsOf(joliet) * Ps3IsoRecords.SectorSize), child.Modified, Ps3IsoRecords.DirectoryFlag, id);
                continue;
            }

            for (int i = 0; i < child.Parts.Count; i++)
            {
                var part = child.Parts[i];
                byte flags = i < child.Parts.Count - 1 ? Ps3IsoRecords.MultiExtentFlag : (byte)0;

                position = Ps3IsoRecords.Fit(position, length);
                position += Ps3IsoRecords.WriteRecord(span[position..], part.Lba, part.Length, child.Modified, flags, id);
            }
        }
    }
}