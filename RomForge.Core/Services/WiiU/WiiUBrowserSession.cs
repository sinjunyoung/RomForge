using Common.Models;
using Common.Services;
using System.Buffers;
using System.IO;
using WiiU.Core.Services;

namespace RomForge.Core.Services.WiiU;

public sealed class WiiUBrowserSession : IBrowserSession
{
    private const int BufferSize = 1024 * 1024;

    private readonly List<ITitleSource> _sources;
    private readonly Dictionary<string, (ITitleSource Source, string InnerPath)> _entries = new(StringComparer.Ordinal);

    public string? RootName { get; }

    public IReadOnlyList<BrowserFile> Files { get; }

    private WiiUBrowserSession(List<ITitleSource> sources)
    {
        _sources = sources;

        var files = new List<BrowserFile>();
        var usedRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var source in sources)
        {
            string root = UniqueRoot($"{source.TitleIdHex}_v{source.TitleVersion}", usedRoots);

            foreach (string innerPath in source.EnumerateFiles())
            {
                string path = $"{root}/{innerPath}";
                long size = source.GetFileSize(innerPath);

                _entries[path] = (source, innerPath);
                files.Add(new BrowserFile(path, size, size, false));
            }
        }

        files.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Path, b.Path));

        Files = files;
        RootName = sources.Count == 1 ? sources[0].TitleIdHex : null;
    }

    public static WiiUBrowserSession Open(IReadOnlyList<string> paths, string? keysTxtPath, CancellationToken ct = default)
    {
        var sources = new List<ITitleSource>();

        try
        {
            foreach (string path in paths)
            {
                ct.ThrowIfCancellationRequested();

                sources.AddRange(Converter.OpenSources(path, keysTxtPath));
            }

            return new WiiUBrowserSession(sources);
        }
        catch
        {
            foreach (var source in sources)
                source.Dispose();

            throw;
        }
    }

    public void Save(BrowserFile file, Stream destination, bool decrypted, Action<long>? onProgress)
    {
        var (source, innerPath) = _entries[file.Path];

        using var stream = source.OpenRead(innerPath);

        var pool = ArrayPool<byte>.Shared;
        byte[] buffer = pool.Rent(BufferSize);

        try
        {
            int read;

            while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                destination.Write(buffer, 0, read);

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
        foreach (var source in _sources)
            source.Dispose();

        _sources.Clear();
    }

    private static string UniqueRoot(string root, HashSet<string> usedRoots)
    {
        string candidate = root;
        int suffix = 2;

        while (!usedRoots.Add(candidate))
            candidate = $"{root}_{suffix++}";

        return candidate;
    }
}
