using Common.Localization;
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
    private const uint UpdateTitleType = 0x0004000E;
    private const uint DlcTitleType = 0x0004008C;

    private readonly List<INcsdSource> _sources;
    private readonly Dictionary<(int Source, int Content), Stream> _streams;
    private readonly Dictionary<string, FileRange> _ranges;

    private readonly record struct FileRange(int SourceIndex, int ContentIndex, long Offset, long Size);

    public string? RootName { get; }

    public IReadOnlyList<BrowserFile> Files { get; }

    private N3dsBrowserSession(List<INcsdSource> sources, string? rootName, List<BrowserFile> files, Dictionary<string, FileRange> ranges, Dictionary<(int Source, int Content), Stream> streams)
    {
        _sources = sources;
        _streams = streams;
        _ranges = ranges;

        RootName = rootName;
        Files = files;
    }

    public static async Task<N3dsBrowserSession> OpenAsync(string path, KeyStore keyStore, CancellationToken ct = default)
    {
        var sources = await OpenSourcesAsync(path, keyStore, ct);
        var streams = new Dictionary<(int Source, int Content), Stream>();

        try
        {
            var files = new List<BrowserFile>();
            var ranges = new Dictionary<string, FileRange>(StringComparer.OrdinalIgnoreCase);
            var usedRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool multiple = sources.Count > 1;
            string? rootName = null;

            for (int s = 0; s < sources.Count; s++)
            {
                var source = sources[s];
                string? prefix = null;

                foreach (var content in source.Contents)
                {
                    ct.ThrowIfCancellationRequested();

                    int index = content.ContentIndex;

                    if (!source.IsContentPresent(index))
                        continue;

                    var (stream, _) = await source.OpenContentDecrypted(index);

                    streams[(s, index)] = stream;

                    byte[] headerBuf = new byte[NcchHeader.Size];

                    stream.Position = 0;

                    await stream.ReadExactlyAsync(headerBuf, ct);

                    var header = NcchHeader.Parse(headerBuf);

                    if (multiple)
                        prefix ??= UniqueRoot(BuildRootLabel(header.ProgramId), usedRoots);
                    else
                        rootName ??= header.ProgramId.ToString("X16");

                    await AddContentEntriesAsync(stream, header, s, index, prefix, files, ranges, ct);
                }
            }

            files.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Path, b.Path));

            return new N3dsBrowserSession(sources, rootName, files, ranges, streams);
        }
        catch
        {
            foreach (var stream in streams.Values)
                await stream.DisposeAsync();

            foreach (var source in sources)
                await source.DisposeAsync();

            throw;
        }
    }

    public void Save(BrowserFile file, Stream destination, bool decrypted, Action<long>? onProgress)
    {
        var range = _ranges[file.Path];
        var stream = _streams[(range.SourceIndex, range.ContentIndex)];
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

        foreach (var source in _sources)
            source.DisposeAsync().AsTask().GetAwaiter().GetResult();

        _sources.Clear();
    }

    private static async Task<List<INcsdSource>> OpenSourcesAsync(string path, KeyStore keyStore, CancellationToken ct)
    {
        var sources = new List<INcsdSource>();

        try
        {
            if (!BundleFormat.IsBundleExtension(path))
            {
                sources.Add(await NcsdSourceOpener.OpenAsync(path, keyStore, null, ct));

                return sources;
            }

            var entries = (await BundleExtractor.ReadEntriesAsync(path, ct)).Where(e => BundleFormat.IsSourceExtension(e.Name)).ToList();

            if (entries.Count == 0)
                throw new InvalidDataException(path);

            foreach (var entry in entries)
                sources.Add(await NcsdSourceOpener.OpenBundleEntryAsync(path, entry, keyStore, null, ct));

            return sources;
        }
        catch
        {
            foreach (var source in sources)
                await source.DisposeAsync();

            throw;
        }
    }

    private static string BuildRootLabel(ulong programId)
    {
        string type = (uint)(programId >> 32) switch
        {
            UpdateTitleType => "(U)",
            DlcTitleType => "(D)",
            _ => "(B)"
        };

        return $"{programId:X16} {type}";
    }

    private static string UniqueRoot(string root, HashSet<string> usedRoots)
    {
        string candidate = root;
        int suffix = 2;

        while (!usedRoots.Add(candidate))
            candidate = $"{root} ({suffix++})";

        return candidate;
    }

    private static async Task AddContentEntriesAsync(Stream stream, NcchHeader header, int sourceIndex, int index, string? prefix, List<BrowserFile> files, Dictionary<string, FileRange> ranges, CancellationToken ct)
    {
        string root = prefix is null ? $"partition{index}" : $"{prefix}/partition{index}";

        void Add(string relativePath, long offset, long size)
        {
            string path = $"{root}/{relativePath}";

            ranges[path] = new FileRange(sourceIndex, index, offset, size);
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
