using Common.Localization;
using PS3.Core.IO;
using PS3.Core.Models;
using System.Buffers;
using System.Buffers.Binary;
using System.Text;

namespace PS3.Core.Services;

public sealed class Ps3PkgReader : IDisposable
{
    private const string FormatName = "PS3 PKG";
    private const int EntrySize = 32;
    private const int MaxEntries = 1_000_000;
    private const int MaxNameSize = 0x400;
    private const int CopyChunkSize = 1024 * 1024;
    private const uint PspKeyFlag = 0x10000000;

    private static readonly byte[] Ps3Key =
    [
        0x2E, 0x7B, 0x71, 0xD7, 0xC9, 0xC9, 0xA1, 0x4E,
        0xA3, 0x22, 0x1F, 0x18, 0x88, 0x28, 0xB8, 0xF8,
    ];

    private static readonly byte[] PspKey =
    [
        0x07, 0xF2, 0xC6, 0x82, 0x90, 0xB5, 0x0D, 0x2C,
        0x33, 0x81, 0x8D, 0x70, 0x9B, 0x60, 0xE6, 0x2B,
    ];

    private readonly Ps3PkgDecryptStream _ps3Data;
    private readonly Ps3PkgDecryptStream? _pspData;
    private readonly Lock _sync = new();

    public Ps3PkgHeader Header { get; }

    public IReadOnlyList<Ps3PkgEntry> Entries { get; }

    private Ps3PkgReader(Ps3PkgDecryptStream ps3Data, Ps3PkgDecryptStream? pspData, Ps3PkgHeader header, IReadOnlyList<Ps3PkgEntry> entries)
    {
        _ps3Data = ps3Data;
        _pspData = pspData;
        Header = header;
        Entries = entries;
    }

    public static Ps3PkgReader Open(string path)
    {
        var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.RandomAccess);
        Ps3PkgDecryptStream? ps3Data = null;
        Ps3PkgDecryptStream? pspData = null;

        try
        {
            var headerBytes = new byte[Ps3PkgHeader.Size];

            if (file.Length < Ps3PkgHeader.Size || file.Read(headerBytes, 0, headerBytes.Length) != headerBytes.Length)
                throw new InvalidDataException(Loc.S.ErrNotFormatFile(FormatName));

            var header = Ps3PkgHeader.Parse(headerBytes) ?? throw new InvalidDataException(Loc.S.ErrNotFormatFile(FormatName));

            if (!(header.IsPs3 || header.IsPsp) || !(header.IsRetail || header.IsDebug))
                throw new NotSupportedException(Loc.S.ErrUnsupportedFormat($"{FormatName} (type 0x{header.Type:X}, revision 0x{header.Revision:X})"));

            if (header.DataOffset < Ps3PkgHeader.Size || header.DataOffset > file.Length)
                throw new InvalidDataException(Loc.S.ErrNotFormatFile(FormatName));

            long dataSize = Math.Min(header.DataSize, file.Length - header.DataOffset);
            IPs3PkgKeystream primary = header.IsDebug ? new Ps3PkgDebugKeystream(header.Digest) : new Ps3PkgAesKeystream(Ps3Key, header.DataIv);

            ps3Data = new Ps3PkgDecryptStream(file, header.DataOffset, dataSize, primary);

            if (header.IsPsp && header.IsRetail)
                pspData = new Ps3PkgDecryptStream(file, header.DataOffset, dataSize, new Ps3PkgAesKeystream(PspKey, header.DataIv), true);

            var entries = ReadEntries(pspData ?? ps3Data, ps3Data, pspData, header.ItemCount, dataSize);

            return new Ps3PkgReader(ps3Data, pspData, header, entries);
        }
        catch
        {
            pspData?.Dispose();

            if (ps3Data is not null)
                ps3Data.Dispose();
            else
                file.Dispose();

            throw;
        }
    }

    public void CopyTo(Ps3PkgEntry entry, Stream destination, Action<long>? onProgress)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(CopyChunkSize);

        try
        {
            lock (_sync)
            {
                var data = _pspData is not null && entry.UsesPspKey ? _pspData : _ps3Data;

                data.Position = entry.DataOffset;

                long remaining = entry.Size;

                while (remaining > 0)
                {
                    int read = data.Read(buffer, 0, (int)Math.Min(CopyChunkSize, remaining));

                    if (read <= 0)
                        throw new EndOfStreamException();

                    destination.Write(buffer, 0, read);
                    remaining -= read;
                    onProgress?.Invoke(read);
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    public int ReadAt(Ps3PkgEntry entry, long position, byte[] buffer, int offset, int count)
    {
        if (position >= entry.Size)
            return 0;

        int length = (int)Math.Min(count, entry.Size - position);

        lock (_sync)
        {
            var data = _pspData is not null && entry.UsesPspKey ? _pspData : _ps3Data;

            data.Position = entry.DataOffset + position;

            return data.Read(buffer, offset, length);
        }
    }

    public void Dispose()
    {
        _pspData?.Dispose();
        _ps3Data.Dispose();
    }

    private static List<Ps3PkgEntry> ReadEntries(Ps3PkgDecryptStream tableData, Ps3PkgDecryptStream ps3Data, Ps3PkgDecryptStream? pspData, uint itemCount, long dataSize)
    {
        if (itemCount > MaxEntries || (long)itemCount * EntrySize > dataSize)
            throw new InvalidDataException(Loc.S.ErrNotFormatFile(FormatName));

        var table = new byte[(int)itemCount * EntrySize];

        tableData.Position = 0;
        tableData.ReadExactly(table);

        var entries = new List<Ps3PkgEntry>((int)itemCount);

        for (int i = 0; i < itemCount; i++)
        {
            var span = table.AsSpan(i * EntrySize, EntrySize);
            uint nameOffset = BinaryPrimitives.ReadUInt32BigEndian(span);
            uint nameSize = BinaryPrimitives.ReadUInt32BigEndian(span[4..]);
            ulong dataOffset = BinaryPrimitives.ReadUInt64BigEndian(span[8..]);
            ulong size = BinaryPrimitives.ReadUInt64BigEndian(span[16..]);
            uint flags = BinaryPrimitives.ReadUInt32BigEndian(span[24..]);

            if (nameSize == 0 || nameSize > MaxNameSize || nameOffset + (long)nameSize > dataSize)
                throw new InvalidDataException(Loc.S.ErrNotFormatFile(FormatName));

            bool isDirectory = (flags & 0xFF) == 4;

            if (!isDirectory && (dataOffset > (ulong)dataSize || size > (ulong)dataSize || dataOffset + size > (ulong)dataSize))
                throw new InvalidDataException(Loc.S.ErrNotFormatFile(FormatName));

            var nameBytes = new byte[nameSize];
            var nameData = pspData is not null && (flags & PspKeyFlag) != 0 ? pspData : ps3Data;

            nameData.Position = nameOffset;
            nameData.ReadExactly(nameBytes);

            string name = NormalizePath(Encoding.UTF8.GetString(nameBytes).TrimEnd('\0'));

            if (name.Length == 0)
                continue;

            entries.Add(new Ps3PkgEntry(name, isDirectory ? 0 : (long)dataOffset, isDirectory ? 0 : (long)size, flags));
        }

        return entries;
    }

    private static string NormalizePath(string name) => string.Join('/', name.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries).Where(part => part != "." && part != ".."));
}