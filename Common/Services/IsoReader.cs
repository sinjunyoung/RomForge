using Common.Localization;
using Common.Models;
using System.Buffers;
using System.Buffers.Binary;
using System.Text;

namespace Common.Services;

public sealed class IsoReader : IDisposable
{
    public const int SectorSize = 2048;

    private const long DescriptorOffset = 16L * SectorSize;
    private const int MaxDepth = 64;
    private const int MaxEntries = 1_000_000;
    private const int MaxDirectorySize = 64 * 1024 * 1024;
    private const int MinRecordSize = 34;
    private const int CopyChunkSize = 1024 * 1024;
    private const byte DirectoryFlag = 0x02;
    private const byte MultiExtentFlag = 0x80;
    private const byte SupplementaryDescriptorType = 2;
    private const byte TerminatorDescriptorType = 255;
    private const int MaxDescriptorScan = 16;
    private const int DateLength = 7;

    private readonly Stream _stream;
    private readonly Lock _sync = new();

    public IReadOnlyList<IsoEntry> Entries { get; }

    public IReadOnlyList<IsoDirectory> Directories { get; }

    public DateTime RootModified { get; }

    private IsoReader(Stream stream, IReadOnlyList<IsoEntry> entries, IReadOnlyList<IsoDirectory> directories, DateTime rootModified)
    {
        _stream = stream;
        Entries = entries;
        Directories = directories;
        RootModified = rootModified;
    }

    public static IsoReader Open(Stream stream, string formatName, bool preferJoliet = false)
    {
        try
        {
            var descriptor = new byte[SectorSize];

            if (stream.Length < DescriptorOffset + SectorSize)
                throw new InvalidDataException(Loc.S.ErrNotFormatFile(formatName));

            stream.Position = DescriptorOffset;
            stream.ReadExactly(descriptor);

            if (descriptor[0] != 1 || !descriptor.AsSpan(1, 5).SequenceEqual("CD001"u8) || BinaryPrimitives.ReadUInt16LittleEndian(descriptor.AsSpan(128)) != SectorSize)
                throw new InvalidDataException(Loc.S.ErrNotFormatFile(formatName));

            byte[]? jolietRoot = preferJoliet ? FindJolietRoot(stream) : null;
            var root = jolietRoot is null ? descriptor.AsSpan(156, MinRecordSize) : jolietRoot.AsSpan();
            uint rootLba = BinaryPrimitives.ReadUInt32LittleEndian(root[2..]);
            uint rootSize = BinaryPrimitives.ReadUInt32LittleEndian(root[10..]);
            var entries = new List<IsoEntry>();
            var directories = new List<IsoDirectory>();

            ReadDirectory(stream, rootLba, rootSize, string.Empty, 0, entries, directories, formatName, jolietRoot is not null);

            return new IsoReader(stream, entries, directories, ReadDate(root.Slice(18, DateLength)));
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    public void CopyTo(IsoEntry entry, Stream destination, Action<long>? onProgress)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(CopyChunkSize);

        try
        {
            lock (_sync)
            {
                foreach (var extent in entry.Extents)
                {
                    _stream.Position = extent.Offset;

                    long remaining = extent.Length;

                    while (remaining > 0)
                    {
                        int read = _stream.Read(buffer, 0, (int)Math.Min(CopyChunkSize, remaining));

                        if (read <= 0)
                            throw new EndOfStreamException();

                        destination.Write(buffer, 0, read);
                        remaining -= read;
                        onProgress?.Invoke(read);
                    }
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    public int ReadAt(IsoEntry entry, long position, Span<byte> buffer)
    {
        long skipped = 0;

        foreach (var extent in entry.Extents)
        {
            if (position < skipped + extent.Length)
            {
                long inside = position - skipped;
                int count = (int)Math.Min(buffer.Length, extent.Length - inside);

                lock (_sync)
                {
                    _stream.Position = extent.Offset + inside;

                    return _stream.Read(buffer[..count]);
                }
            }

            skipped += extent.Length;
        }

        return 0;
    }

    public byte[] ReadSectors(int firstSector, int count)
    {
        lock (_sync)
        {
            long offset = (long)firstSector * SectorSize;
            int length = (int)Math.Max(0, Math.Min((long)count * SectorSize, _stream.Length - offset));
            var data = new byte[length];

            _stream.Position = offset;
            _stream.ReadExactly(data);

            return data;
        }
    }

    public void Dispose() => _stream.Dispose();

    private static DateTime ReadDate(ReadOnlySpan<byte> value)
    {
        try
        {
            return new DateTime(1900 + value[0], value[1], value[2], value[3], value[4], value[5], DateTimeKind.Utc).AddMinutes(-(sbyte)value[6] * 15);
        }
        catch (ArgumentOutOfRangeException)
        {
            return default;
        }
    }

    private static byte[]? FindJolietRoot(Stream stream)
    {
        var sector = new byte[SectorSize];

        for (int i = 1; i <= MaxDescriptorScan; i++)
        {
            long offset = DescriptorOffset + (long)i * SectorSize;

            if (offset + SectorSize > stream.Length)
                return null;

            stream.Position = offset;
            stream.ReadExactly(sector);

            if (!sector.AsSpan(1, 5).SequenceEqual("CD001"u8) || sector[0] == TerminatorDescriptorType)
                return null;

            if (sector[0] == SupplementaryDescriptorType && sector[88] == 0x25 && sector[89] == 0x2F && sector[90] is 0x40 or 0x43 or 0x45 && BinaryPrimitives.ReadUInt16LittleEndian(sector.AsSpan(128)) == SectorSize)
                return sector.AsSpan(156, MinRecordSize).ToArray();
        }

        return null;
    }

    private static void ReadDirectory(Stream stream, uint lba, uint size, string prefix, int depth, List<IsoEntry> entries, List<IsoDirectory> directories, string formatName, bool joliet)
    {
        long offset = lba * (long)SectorSize;

        if (size == 0)
            return;

        if (size > MaxDirectorySize || offset + size > stream.Length)
            throw new InvalidDataException(Loc.S.ErrNotFormatFile(formatName));

        var data = new byte[size];

        stream.Position = offset;
        stream.ReadExactly(data);

        List<IsoExtent>? pending = null;
        string? pendingPath = null;
        int position = 0;

        while (position < data.Length)
        {
            int recordLength = data[position];

            if (recordLength == 0)
            {
                position = (position / SectorSize + 1) * SectorSize;
                continue;
            }

            if (recordLength < MinRecordSize || position + recordLength > data.Length)
                throw new InvalidDataException(Loc.S.ErrNotFormatFile(formatName));

            var record = data.AsSpan(position, recordLength);

            position += recordLength;

            int nameLength = record[32];

            if (33 + nameLength > recordLength)
                throw new InvalidDataException(Loc.S.ErrNotFormatFile(formatName));

            if (nameLength == 1 && record[33] <= 1)
                continue;

            string name = joliet ? Encoding.BigEndianUnicode.GetString(record.Slice(33, nameLength)) : Encoding.Latin1.GetString(record.Slice(33, nameLength));
            int version = name.IndexOf(';');

            if (version >= 0)
                name = name[..version];

            name = name.TrimEnd('.');

            if (name.Length == 0)
                continue;

            string path = prefix.Length == 0 ? name : prefix + "/" + name;
            byte flags = record[25];
            uint extentLba = BinaryPrimitives.ReadUInt32LittleEndian(record[2..]);
            uint extentSize = BinaryPrimitives.ReadUInt32LittleEndian(record[10..]);

            if ((flags & DirectoryFlag) != 0)
            {
                if (depth >= MaxDepth)
                    throw new InvalidDataException(Loc.S.ErrNotFormatFile(formatName));

                directories.Add(new IsoDirectory(path, ReadDate(record.Slice(18, DateLength))));
                ReadDirectory(stream, extentLba, extentSize, path, depth + 1, entries, directories, formatName, joliet);
                continue;
            }

            if (pending is null || pendingPath != path)
            {
                pending = [];
                pendingPath = path;
            }

            pending.Add(new IsoExtent(extentLba * (long)SectorSize, extentSize));

            if ((flags & MultiExtentFlag) != 0)
                continue;

            if (entries.Count >= MaxEntries)
                throw new InvalidDataException(Loc.S.ErrNotFormatFile(formatName));

            entries.Add(new IsoEntry(path, pending.Sum(e => e.Length), pending, ReadDate(record.Slice(18, DateLength))));

            pending = null;
            pendingPath = null;
        }
    }
}