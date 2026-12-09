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

    private readonly Stream _stream;
    private readonly Lock _sync = new();

    public IReadOnlyList<IsoEntry> Entries { get; }

    private IsoReader(Stream stream, IReadOnlyList<IsoEntry> entries)
    {
        _stream = stream;
        Entries = entries;
    }

    public static IsoReader Open(Stream stream, string formatName)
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

            var root = descriptor.AsSpan(156, MinRecordSize);
            uint rootLba = BinaryPrimitives.ReadUInt32LittleEndian(root[2..]);
            uint rootSize = BinaryPrimitives.ReadUInt32LittleEndian(root[10..]);
            var entries = new List<IsoEntry>();

            ReadDirectory(stream, rootLba, rootSize, string.Empty, 0, entries, formatName);

            return new IsoReader(stream, entries);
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

    public void Dispose() => _stream.Dispose();

    private static void ReadDirectory(Stream stream, uint lba, uint size, string prefix, int depth, List<IsoEntry> entries, string formatName)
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

            string name = Encoding.Latin1.GetString(record.Slice(33, nameLength));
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

                ReadDirectory(stream, extentLba, extentSize, path, depth + 1, entries, formatName);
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

            entries.Add(new IsoEntry(path, pending.Sum(e => e.Length), pending));

            pending = null;
            pendingPath = null;
        }
    }
}