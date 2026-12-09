using Common.Models;
using Common.Services;
using PS3.Core.Models;

namespace PS3.Core.Services;

public sealed class Ps3PkgBrowserSession : IBrowserSession
{
    private readonly Ps3PkgReader _reader;
    private readonly Dictionary<string, Ps3PkgEntry> _entries = new(StringComparer.OrdinalIgnoreCase);

    public string PkgPath { get; }

    public string? RootName { get; }

    public string ContentId => _reader.Header.ContentId;

    public IReadOnlyList<BrowserFile> Files { get; }

    private Ps3PkgBrowserSession(string pkgPath, Ps3PkgReader reader)
    {
        PkgPath = pkgPath;
        _reader = reader;
        RootName = LooksLikeTitleId(reader.Header.TitleId) ? reader.Header.TitleId : Path.GetFileNameWithoutExtension(pkgPath);

        foreach (var entry in reader.Entries.Where(e => !e.IsDirectory))
            _entries[entry.Path] = entry;

        Files = [.. _entries.Values
            .OrderBy(e => e.Path, StringComparer.OrdinalIgnoreCase)
            .Select(e => new BrowserFile(e.Path, e.Size, e.Size, false))];
    }

    public static Ps3PkgBrowserSession Open(string pkgPath)
    {
        var reader = Ps3PkgReader.Open(pkgPath);

        try
        {
            return new Ps3PkgBrowserSession(pkgPath, reader);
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

    private static bool LooksLikeTitleId(string value) => value.Length == 9 && value.Take(4).All(char.IsAsciiLetterUpper) && value.Skip(4).All(char.IsAsciiDigit);
}