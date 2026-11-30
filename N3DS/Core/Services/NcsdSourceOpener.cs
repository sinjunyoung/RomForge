using Common.Localization;
using Common.Models;
using N3DS.Core.Crypto;
using N3DS.Core.Interfaces;

namespace N3DS.Core.Services;

public static class NcsdSourceOpener
{
    public static bool IsSupported(string path) => Path.GetExtension(path).ToLowerInvariant() is ".cia" or ".cci" or ".zcci" or ".3ds";

    public static async Task<INcsdSource> OpenAsync(string path, KeyStore keyStore, Action<string, LogLevel>? log = null, CancellationToken ct = default)
    {
        string ext = Path.GetExtension(path).ToLowerInvariant();

        return ext switch
        {
            ".cia" => await new CiaReader(keyStore).OpenAsync(path, log, ct),
            ".cci" or ".zcci" or ".3ds" => await CciSource.OpenAsync(path, keyStore, log, ct),
            _ => throw new NotSupportedException(Loc.S.ErrUnsupportedFormat(ext))
        };
    }
}
