using Common.Localization;
using Common.Models;
using N3DS.Core.Crypto;
using N3DS.Core.Interfaces;
using N3DS.Core.Models;

namespace N3DS.Core.Services;

public static class NcsdSourceOpener
{
    public static bool IsSupported(string path) => Path.GetExtension(path).ToLowerInvariant() is ".cia" or ".cci" or ".zcci" or ".3ds" or ".bcci" or ".bcia";

    public static async Task<INcsdSource> OpenAsync(string path, KeyStore keyStore, Action<string, LogLevel>? log = null, CancellationToken ct = default)
    {
        if (BundleFormat.IsBundleExtension(path))
            return await OpenBundleEntryAsync(path, await BundleExtractor.FindMainEntryAsync(path, ct), keyStore, log, ct);

        string ext = Path.GetExtension(path).ToLowerInvariant();

        return ext switch
        {
            ".cia" => await new CiaReader(keyStore).OpenAsync(path, log, ct),
            ".cci" or ".zcci" or ".3ds" => await CciSource.OpenAsync(path, keyStore, log, ct),
            _ => throw new NotSupportedException(Loc.S.ErrUnsupportedFormat(ext))
        };
    }

    public static async Task<INcsdSource> OpenBundleEntryAsync(string bundlePath, BundleEntry entry, KeyStore keyStore, Action<string, LogLevel>? log = null, CancellationToken ct = default)
    {
        string ext = Path.GetExtension(entry.Name).ToLowerInvariant();
        var stream = BundleExtractor.OpenEntry(bundlePath, entry);

        try
        {
            return ext switch
            {
                ".cia" => await new CiaReader(keyStore).ParseAsync(stream, log, ct),
                ".cci" or ".zcci" or ".3ds" => await CciSource.OpenAsync(stream, keyStore, log, ct),
                _ => throw new NotSupportedException(Loc.S.ErrUnsupportedFormat(ext))
            };
        }
        catch
        {
            await stream.DisposeAsync();
            throw;
        }
    }
}