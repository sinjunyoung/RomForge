using Common.Localization;
using Common.Models;
using Common.Services;
using PS3.Core.Crypto;
using PS3.Core.IO;
using PS3.Core.Models;

namespace PS3.Core.Services;

public sealed class Ps3PkgBrowserSession : IBrowserSession
{
    private const string EdatExtension = ".edat";

    private readonly Ps3PkgReader _reader;
    private readonly Dictionary<string, Ps3PkgEntry> _entries = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Ps3EdatHeader> _edats = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, byte[]> _raps = new(StringComparer.OrdinalIgnoreCase);

    public string PkgPath { get; }

    public string? RootName { get; }

    public string ContentId => _reader.Header.ContentId;

    public bool IsPatchPackage => _reader.IsPatchPackage;

    public string? RapPath
    {
        get;
        set
        {
            if (string.Equals(field, value, StringComparison.Ordinal))
                return;

            field = value;
            _raps.Clear();
        }
    }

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
            .Select(ToBrowserFile)];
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

    public string? FindDecryptBlocker(IEnumerable<BrowserFile> files)
    {
        foreach (var file in files)
        {
            if (!_edats.TryGetValue(file.Path, out var header))
                continue;

            if (!header.IsSupported(_entries[file.Path].Size))
                return Loc.S.ErrPs3EdatUnsupported;

            if (header.NeedsRap && FindRap(header.ContentId) is null)
                return Loc.S.ErrPs3EdatRapRequired(header.ContentId);

            if (!header.NeedsRap && Ps3EdatKeyResolver.Resolve(header, null) is null)
                return Loc.S.ErrPs3EdatKlicRequired(header.ContentId);
        }

        return null;
    }

    public void Save(BrowserFile file, Stream destination, bool decrypted, Action<long>? onProgress)
    {
        if (!_entries.TryGetValue(file.Path, out var entry))
            throw new FileNotFoundException(file.Path);

        if (!decrypted || !_edats.TryGetValue(file.Path, out var header))
        {
            _reader.CopyTo(entry, destination, onProgress);
            return;
        }

        if (!header.IsSupported(entry.Size))
            throw new NotSupportedException(Loc.S.ErrPs3EdatUnsupported);

        var key = Ps3EdatKeyResolver.Resolve(header, header.NeedsRap ? FindRap(header.ContentId) : null)
            ?? throw new InvalidOperationException(header.NeedsRap ? Loc.S.ErrPs3EdatRapRequired(header.ContentId) : Loc.S.ErrPs3EdatKlicRequired(header.ContentId));

        using var source = new Ps3PkgEntryStream(_reader, entry);

        Ps3EdatDecryptor.CopyTo(source, header, key, destination, onProgress);
    }

    public string? FindDevKlicensee()
    {
        foreach (var (path, header) in _edats)
        {
            if (header.IsFreeLicense && header.IsSupported(_entries[path].Size) && Ps3EdatKeyResolver.Resolve(header, null) is { } klicensee)
                return Convert.ToHexString(klicensee);
        }

        return null;
    }

    public void Dispose() => _reader.Dispose();

    private BrowserFile ToBrowserFile(Ps3PkgEntry entry)
    {
        var header = ReadEdatHeader(entry);

        if (header is null)
            return new BrowserFile(entry.Path, entry.Size, entry.Size, false);

        _edats[entry.Path] = header;

        return new BrowserFile(entry.Path, header.FileSize, entry.Size, true);
    }

    private Ps3EdatHeader? ReadEdatHeader(Ps3PkgEntry entry)
    {
        if (!entry.Path.EndsWith(EdatExtension, StringComparison.OrdinalIgnoreCase) || entry.Size < Ps3EdatHeader.HeaderSize)
            return null;

        var buffer = new byte[Ps3EdatHeader.HeaderSize];

        using var stream = new Ps3PkgEntryStream(_reader, entry);

        stream.ReadExactly(buffer);

        return Ps3EdatHeader.Parse(buffer);
    }

    private byte[]? FindRap(string contentId)
    {
        if (_raps.TryGetValue(contentId, out var cached))
            return cached;

        var rap = Ps3RapStore.Find(PkgPath, contentId, RapPath);

        if (rap is not null)
            _raps[contentId] = rap;

        return rap;
    }

    private static bool LooksLikeTitleId(string value) => value.Length == 9 && value.Take(4).All(char.IsAsciiLetterUpper) && value.Skip(4).All(char.IsAsciiDigit);
}
