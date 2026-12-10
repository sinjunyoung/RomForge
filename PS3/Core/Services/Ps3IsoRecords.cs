using System.Buffers.Binary;
using PS3.Core.Models;

namespace PS3.Core.Services;

public static class Ps3IsoRecords
{
    public const int SectorSize = 2048;
    public const int FixedRecordLength = 33;
    public const int DotRecordLength = 40;
    public const int DescriptorRootLength = 34;
    public const int RecordPadding = 6;
    public const int MaxRecordLength = 255;
    public const byte DirectoryFlag = 0x02;
    public const byte MultiExtentFlag = 0x80;

    public static int RecordLength(int idLength) => (FixedRecordLength + idLength + RecordPadding + 1) & ~1;

    public static int Fit(int position, int length) => (position % SectorSize) + length > SectorSize ? (position / SectorSize + 1) * SectorSize : position;

    public static IReadOnlyList<Ps3IsoNode> Ordered(Ps3IsoNode directory)
    {
        var files = directory.Children.Where(c => !c.IsDirectory).ToList();

        files.Sort(CompareNames);

        return [.. files, .. directory.Children.Where(c => c.IsDirectory).OrderBy(c => c.PrimaryNumber)];
    }

    public static int CompareNames(Ps3IsoNode a, Ps3IsoNode b)
    {
        int result = string.CompareOrdinal(a.Name.ToUpperInvariant(), b.Name.ToUpperInvariant());
        return result != 0 ? result : string.CompareOrdinal(a.Name, b.Name);
    }

    public static int RecordsOf(Ps3IsoNode node, uint maxPartLength) => node.IsDirectory || node.Size == 0 ? 1 : (int)((node.Size + maxPartLength - 1) / maxPartLength);

    public static int WriteRecord(Span<byte> destination, long extent, uint size, DateTime modified, byte flags, ReadOnlySpan<byte> id)
    {
        int length = RecordLength(id.Length);

        destination[..length].Clear();
        destination[0] = (byte)length;

        WriteBoth32(destination[2..], (uint)extent);
        WriteBoth32(destination[10..], size);
        WriteDate(destination.Slice(18, 7), modified);

        destination[25] = flags;

        WriteBoth16(destination[28..], 1);

        destination[32] = (byte)id.Length;

        id.CopyTo(destination[33..]);

        return length;
    }

    public static void WriteDescriptorRoot(Span<byte> destination, long extent, uint size, DateTime modified)
    {
        Span<byte> record = stackalloc byte[DotRecordLength];

        WriteRecord(record, extent, size, modified, DirectoryFlag, [0]);

        record[0] = DescriptorRootLength;
        record[..DescriptorRootLength].CopyTo(destination);
    }

    public static void WriteBoth32(Span<byte> destination, uint value)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(destination, value);
        BinaryPrimitives.WriteUInt32BigEndian(destination[4..], value);
    }

    public static void WriteBoth16(Span<byte> destination, ushort value)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(destination, value);
        BinaryPrimitives.WriteUInt16BigEndian(destination[2..], value);
    }

    public static void WriteDate(Span<byte> destination, DateTime value)
    {
        var utc = value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : value;

        destination[0] = (byte)Math.Clamp(utc.Year - 1900, 0, 255);
        destination[1] = (byte)utc.Month;
        destination[2] = (byte)utc.Day;
        destination[3] = (byte)utc.Hour;
        destination[4] = (byte)utc.Minute;
        destination[5] = (byte)utc.Second;
        destination[6] = 0;
    }
}