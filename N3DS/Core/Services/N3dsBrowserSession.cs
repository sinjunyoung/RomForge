using Common.Models;
using Common.Services;
using N3DS.Core.Crypto;
using N3DS.Core.Interfaces;
using N3DS.Core.Models;
using System.Buffers;

namespace N3DS.Core.Services;

public sealed class N3dsBrowserSession : IBrowserSession
{
    private const int MediaUnit = 0x200;
    private const int ExHeaderSize = 0x800;

    private readonly INcsdSource _source;
    private readonly Dictionary<int, Stream> _streams;
    private readonly Dictionary<string, FileRange> _ranges;

    private readonly record struct FileRange(int ContentIndex, long Offset, long Size);

    public string? RootName { get; }

    public IReadOnlyList<BrowserFile> Files { get; }

    private N3dsBrowserSession(INcsdSource source, string? rootName, List<BrowserFile> files, Dictionary<string, FileRange> ranges, Dictionary<int, Stream> streams)
    {
        _source = source;
        _streams = streams;
        _ranges = ranges;

        RootName = rootName;
        Files = files;
    }

    public static async Task<N3dsBrowserSession> OpenAsync(string path, KeyStore keyStore, CancellationToken ct = default)
    {
        var source = await NcsdSourceOpener.OpenAsync(path, keyStore, null, ct);
        var streams = new Dictionary<int, Stream>();

        try
        {
            var files = new List<BrowserFile>();
            var ranges = new Dictionary<string, FileRange>(StringComparer.OrdinalIgnoreCase);
            string? rootName = null;

            foreach (var content in source.Contents)
            {
                ct.ThrowIfCancellationRequested();

                int index = content.ContentIndex;

                if (!source.IsContentPresent(index))
                    continue;

                var (stream, _) = await source.OpenContentDecrypted(index);

                streams[index] = stream;

                byte[] headerBuf = new byte[NcchHeader.Size];

                stream.Position = 0;

                await stream.ReadExactlyAsync(headerBuf, ct);

                var header = NcchHeader.Parse(headerBuf);

                rootName ??= header.ProgramId.ToString("X16");

                await AddContentEntriesAsync(stream, header, index, files, ranges, ct);
            }

            files.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Path, b.Path));

            return new N3dsBrowserSession(source, rootName, files, ranges, streams);
        }
        catch
        {
            foreach (var stream in streams.Values)
                await stream.DisposeAsync();

            await source.DisposeAsync();

            throw;
        }
    }

    public void Save(BrowserFile file, Stream destination, bool decrypted, Action<long>? onProgress)
    {
        var range = _ranges[file.Path];
        var stream = _streams[range.ContentIndex];
        var pool = ArrayPool<byte>.Shared;
        byte[] buffer = pool.Rent(1024 * 1024);

        try
        {
            stream.Position = range.Offset;

            long remaining = range.Size;

            while (remaining > 0)
            {
                int read = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining));

                if (read == 0)
                    throw new EndOfStreamException();

                destination.Write(buffer, 0, read);

                remaining -= read;

                onProgress?.Invoke(read);
            }
        }
        finally
        {
            pool.Return(buffer);
        }
    }

    public void Dispose()
    {
        foreach (var stream in _streams.Values)
            stream.Dispose();

        _streams.Clear();

        _source.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    private static async Task AddContentEntriesAsync(Stream stream, NcchHeader header, int index, List<BrowserFile> files, Dictionary<string, FileRange> ranges, CancellationToken ct)
    {
        string root = $"partition{index}";

        void Add(string relativePath, long offset, long size)
        {
            string path = $"{root}/{relativePath}";

            ranges[path] = new FileRange(index, offset, size);
            files.Add(new BrowserFile(path, size, size, false));
        }

        Add("header.bin", 0, NcchHeader.Size);

        if (header.ExtendedHeaderSize > 0)
            Add("exheader.bin", MediaUnit, ExHeaderSize);

        if (header.LogoOffset > 0 && header.LogoSize > 0)
            Add("logo.bin", (long)header.LogoOffset * MediaUnit, (long)header.LogoSize * MediaUnit);

        if (header.PlainRegionOffset > 0 && header.PlainRegionSize > 0)
            Add("plain.bin", (long)header.PlainRegionOffset * MediaUnit, (long)header.PlainRegionSize * MediaUnit);

        if (header.ExefsOffset > 0 && header.ExefsSize > 0)
            await AddExeFsEntriesAsync(stream, header, Add, ct);

        if (header.RomfsOffset > 0 && header.RomfsSize > 0)
            await AddRomFsEntriesAsync(stream, header, Add, ct);
    }

    private static async Task AddExeFsEntriesAsync(Stream stream, NcchHeader header, Action<string, long, long> add, CancellationToken ct)
    {
        long exeFsOffset = (long)header.ExefsOffset * MediaUnit;
        byte[] buffer = new byte[ExeFsHeader.Size];

        try
        {
            stream.Position = exeFsOffset;

            await stream.ReadExactlyAsync(buffer, ct);

            var exeFs = ExeFsHeader.Parse(buffer);

            if (exeFs.Entries[0].Name.Length == 0 || exeFs.Entries[0].Offset != 0)
                return;

            long dataBase = exeFsOffset + ExeFsHeader.Size;

            foreach (var entry in exeFs.Entries)
            {
                if (entry.Size == 0)
                    continue;

                string baseName = entry.Name.StartsWith('.') ? entry.Name[1..] : entry.Name;

                add($"exefs/{baseName}.bin", dataBase + entry.Offset, entry.Size);
            }
        }
        catch (InvalidDataException) { }
    }

    private static async Task AddRomFsEntriesAsync(Stream stream, NcchHeader header, Action<string, long, long> add, CancellationToken ct)
    {
        try
        {
            var romFs = await RomFsUnpacker.UnpackAsync(stream, header, ct);
            long dataBase = romFs.DataLevel2Offset + romFs.RomFsHeader.DataOffset;

            foreach (var file in romFs.Files)
                add($"romfs/{file.FullPath.TrimStart('/')}", dataBase + (long)file.DataOffset, (long)file.DataSize);
        }
        catch (InvalidDataException) { }
    }
}
