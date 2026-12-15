using CHD.Core.Interop;
using Common.Localization;
using CHD.Core.Interop.Enums;
using CHD.Core.Services;

namespace PSP.PBP.Services;

public static class RawDiscProcessor
{
    public static ResolvedDisc Resolve(string filePath)
    {
        string ext = Path.GetExtension(filePath).ToLower();

        if (ext == ".cue")
            return CuePreprocessor.Resolve(filePath);
        else if (ext == ".chd")
        {
            var wrapper = new LibChdrWrapper();
            var error = wrapper.Open(filePath);
            if (error != ChdrError.CHDERR_NONE)
                throw new Exception(Loc.S.ErrChdOpenFailed(LibChdrWrapper.GetErrorString(error)));

            try
            {
                var info = ChdInfoReader.ReadChdInfo(filePath);

                long totalSize = ChdmanService.CalculateOriginalSize(info);
                long rawStreamLength = (info?.Tracks ?? []).Sum(t => (long)t.Frames * 2352);
                var stream = new ChdReadStream(wrapper, rawStreamLength, info, ownsWrapper: true);
                var cueFile = CueFileReader.BuildCueFromChdInfo(info);
                byte[] tocData = TocBuilder.BuildToc(cueFile, (uint)totalSize);

                return ResolvedDisc.Create(stream, stream.Length, tocData);
            }
            catch
            {
                wrapper.Dispose();
                throw;
            }
        }

        throw new NotSupportedException(Loc.S.ErrUnsupportedExtension(ext));
    }
}