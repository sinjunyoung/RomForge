using CHD.Core.Interop;
using CHD.Core.Interop.Enums;
using CHD.Core.Models;
using Common.Localization;

namespace PSP.Core.Services;

public static class ChdIsoStreamFactory
{
    private const int LogicalSectorSize = 2048;

    public static Stream? TryOpen(string chdPath, ChdInfo info)
    {
        if (info.SourceType is not (ChdSourceType.DVD or ChdSourceType.ISO))
            return null;

        var wrapper = new LibChdrWrapper();
        var error = wrapper.Open(chdPath);

        if (error != ChdrError.CHDERR_NONE)
        {
            wrapper.Dispose();
            throw new InvalidDataException(Loc.S.ErrChdOpenFailed(LibChdrWrapper.GetErrorString(error)));
        }

        if (info.SourceType == ChdSourceType.DVD)
            return new ChdReadStream(wrapper, (long)info.LogicalBytes, true);

        var track = info.Tracks?[0];

        return new ChdCdReadStream(wrapper, (long)(track?.Frames ?? 0) * LogicalSectorSize, track?.TrackType, true);
    }
}
