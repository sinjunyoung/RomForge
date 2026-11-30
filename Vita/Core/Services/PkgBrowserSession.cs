using Common.Localization;
using Common.Models;
using Common.Services;
using Vita.Core.Models;

namespace Vita.Core.Services;

public sealed class PkgBrowserSession : IBrowserSession
{
    private readonly PkgSourceAccessor _accessor;
    private readonly PfsFileTable? _table;
    private readonly Dictionary<string, int> _pfsIndex = new(StringComparer.OrdinalIgnoreCase);
    private byte[]? _klicensee;
    private string? _klicenseeSource;

    public IReadOnlyList<BrowserFile> Files { get; }

    public PkgProbeResult? Probe { get; }

    public string? License { get; set; }

    public string? RootName => Probe?.TitleId;

    public string ContentId => _accessor.Header.ContentId;

    private PkgBrowserSession(PkgSourceAccessor accessor)
    {
        _accessor = accessor;

        try
        {
            Probe = PkgProbe.Probe(_accessor);
        }
        catch
        {
            Probe = null;
        }

        try
        {
            _table = NoNpDrmDecryptor.ParseFileTable(_accessor, string.Empty);
        }
        catch
        {
            _table = null;
        }

        if (_table is not null)
        {
            for (int i = 0; i < _table.Entries.Count; i++)
            {
                var entry = _table.Entries[i];

                if (!entry.Type.IsDirectory())
                    _pfsIndex[PatchShared.NormalizeZipPath(entry.RelativePath ?? entry.Name)] = i;
            }
        }

        Files = [.. _accessor.EnumerateAllFiles().Select(CreateFile).OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase)];
    }

    public static PkgBrowserSession Open(string pkgPath)
    {
        var accessor = new PkgSourceAccessor(pkgPath);

        try
        {
            return new PkgBrowserSession(accessor);
        }
        catch
        {
            accessor.Dispose();

            throw;
        }
    }

    public void Save(BrowserFile file, Stream destination, bool decrypted, Action<long>? onProgress)
    {
        if (decrypted && file.IsEncrypted && _table is not null && _pfsIndex.TryGetValue(file.Path, out int index))
        {
            NoNpDrmDecryptor.DecryptEntryTo(_accessor, string.Empty, GetKlicensee(), _table.Entries[index], _table.UnicvEntries[index], _table.FilesSalt, destination, onProgress);

            return;
        }

        _accessor.CopyTo(file.Path, destination, onProgress);
    }

    public void Dispose() => _accessor.Dispose();

    private byte[] GetKlicensee()
    {
        string license = License ?? throw new InvalidOperationException(Loc.S.ErrPkgBrowserLicenseRequired);

        if (_klicensee is null || !string.Equals(_klicenseeSource, license, StringComparison.Ordinal))
        {
            _klicensee = Probe?.Category == ContentCategory.Patch ? PkgLicenseResolver.ResolveKlicenseeForPatch(license, ContentId) : PkgLicenseResolver.ResolveKlicensee(license, ContentId);
            _klicenseeSource = license;
        }

        return _klicensee;
    }

    private BrowserFile CreateFile(string path)
    {
        long rawSize = _accessor.GetFileSize(path);

        if (_table is null || !_pfsIndex.TryGetValue(path, out int index))
            return new BrowserFile(path, rawSize, rawSize, false);

        var entry = _table.Entries[index];
        bool encrypted = entry.Type.IsEncrypted() && _table.UnicvEntries[index].NSectors > 0 && rawSize > 0;

        return new BrowserFile(path, entry.Size, rawSize, encrypted);
    }
}
