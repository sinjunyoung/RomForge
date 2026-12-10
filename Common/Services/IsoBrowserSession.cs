using Common.Models;

namespace Common.Services;

public sealed class IsoBrowserSession : IBrowserSession
{
    private readonly IsoReader _reader;
    private readonly Dictionary<string, IsoEntry> _entries = new(StringComparer.OrdinalIgnoreCase);

    public string IsoPath { get; }

    public string? RootName { get; }

    public IReadOnlyList<BrowserFile> Files { get; }

    public IReadOnlyList<string> Directories { get; }

    private IsoBrowserSession(string isoPath, IsoReader reader)
    {
        IsoPath = isoPath;
        _reader = reader;
        RootName = Path.GetFileNameWithoutExtension(isoPath);
        Directories = [.. reader.Directories.Select(d => d.Path)];

        foreach (var entry in reader.Entries)
            _entries[entry.Path] = entry;

        Files = [.. _entries.Values
            .OrderBy(e => e.Path, StringComparer.OrdinalIgnoreCase)
            .Select(e => new BrowserFile(e.Path, e.Size, e.Size, false))];
    }

    public static IsoBrowserSession Open(string isoPath, string formatName, bool preferJoliet = false) => Open(new FileStream(isoPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.RandomAccess), isoPath, formatName, preferJoliet);

    public static IsoBrowserSession Open(Stream stream, string isoPath, string formatName, bool preferJoliet = false)
    {
        var reader = IsoReader.Open(stream, formatName, preferJoliet);

        try
        {
            return new IsoBrowserSession(isoPath, reader);
        }
        catch
        {
            reader.Dispose();
            throw;
        }
    }

    public void Save(BrowserFile file, Stream destination, bool decrypted, Action<long>? onProgress)
    {
        if (!_entries.TryGetValue(file.Path, out var entry))
            throw new FileNotFoundException(file.Path);

        _reader.CopyTo(entry, destination, onProgress);
    }

    public void Dispose() => _reader.Dispose();
}