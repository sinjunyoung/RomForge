using CHD.Core.Services;
using Common.Localization;

namespace PSP.Core.Services;

public static class PspDiscStream
{
    public static Stream Open(string path, string formatName)
    {
        string extension = Path.GetExtension(path).ToLowerInvariant();

        if (extension == ".chd")
            return ChdIsoStreamFactory.TryOpen(path, ChdInfoReader.ReadChdInfo(path)) ?? throw new InvalidDataException(Loc.S.ErrNotFormatFile(formatName));

        var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.RandomAccess);

        if (extension is not (".cso" or ".zso"))
            return file;

        try
        {
            return new CsoReadStream(CsoReader.Open(file, false));
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }
}
