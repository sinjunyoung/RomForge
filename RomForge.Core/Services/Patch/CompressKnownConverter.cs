using CD.Core.Services.Readers;
using Common.Localization;
using CD.Core.Services.Writers;
using CHD.Core.Services;
using Common.Models;
using N3DS.Core.Services;
using RomForge.Core.Models.Compression;
using System.IO;
using WiiGC.Core.Services;

namespace RomForge.Core.Services.Patch;

public class CompressKnownConverter(Action<string, LogLevel>? log, IProgress<ProgressInfo>? progress, int wiiGcCompressLevel)
{
    public async Task ConvertAsync(DetectResult detected, string outputPath, string? outputCuePath, List<string> copiedTrackPaths, string? outputCcdPath, string? outputGdiPath, string outputDir, CancellationToken ct)
    {
        switch (detected.Format)
        {
            case RomFormat.Ccd:
                {
                    progress?.Report(new ProgressInfo { Label = Loc.S.ProgressConvertingBinCue, Percent = 0 });

                    var discReader = DiscImageReaderFactory.Resolve(outputCcdPath!);
                    var discImage = discReader.Read(outputCcdPath!);
                    var tempCuePath = await BinCueWriter.WriteAsync(discImage, outputDir, Path.GetFileNameWithoutExtension(outputPath), progress, ct);
                    var tempBinPath = Path.ChangeExtension(tempCuePath, ".bin");

                    try
                    {
                        progress?.Report(new ProgressInfo { Label = Loc.S.ProgressConvertingChd, Percent = 0 });

                        FileConverter converter = new(AppConfig.Instance.Chdman.Compression);

                        converter.LogMessage += (_, e) => log?.Invoke(e.Message, e.Level);

                        var chdResult = await converter.ConvertFileAsync(tempCuePath, null, progress, null, ct);

                        if (!chdResult.Success)
                            throw new Exception(Loc.S.ErrChdConvertFailed(chdResult.Message));

                        File.Delete(outputPath);
                        File.Delete(outputCcdPath!);

                        var subPath = Path.ChangeExtension(outputCcdPath, ".sub");

                        if (File.Exists(subPath))
                            File.Delete(subPath);
                    }
                    finally
                    {
                        if (File.Exists(tempCuePath))
                            File.Delete(tempCuePath);

                        if (File.Exists(tempBinPath))
                            File.Delete(tempBinPath);
                    }

                    break;
                }
            case RomFormat.Bin:
                {
                    progress?.Report(new ProgressInfo { Label = Loc.S.ProgressConvertingChd, Percent = 0 });

                    FileConverter converter = new(AppConfig.Instance.Chdman.Compression);

                    converter.LogMessage += (_, e) => log?.Invoke(e.Message, e.Level);

                    var chdResult = await converter.ConvertFileAsync(outputCuePath!, null, progress, null, ct);

                    if (!chdResult.Success)
                        throw new Exception(Loc.S.ErrChdConvertFailed(chdResult.Message));

                    File.Delete(outputPath);
                    File.Delete(outputCuePath!);

                    foreach (var trackPath in copiedTrackPaths)
                        if (File.Exists(trackPath))
                            File.Delete(trackPath);

                    copiedTrackPaths.Clear();

                    break;
                }
            case RomFormat.Gdi:
                {
                    progress?.Report(new ProgressInfo { Label = Loc.S.ProgressConvertingChd, Percent = 0 });

                    FileConverter converter = new(AppConfig.Instance.Chdman.Compression);

                    converter.LogMessage += (_, e) => log?.Invoke(e.Message, e.Level);

                    var chdResult = await converter.ConvertFileAsync(outputGdiPath!, null, progress, null, ct);

                    if (!chdResult.Success)
                        throw new Exception(Loc.S.ErrChdConvertFailed(chdResult.Message));

                    File.Delete(outputPath);
                    File.Delete(outputGdiPath!);

                    foreach (var trackPath in copiedTrackPaths)
                        if (File.Exists(trackPath))
                            File.Delete(trackPath);

                    copiedTrackPaths.Clear();

                    break;
                }
            case RomFormat.Iso:
                {
                    progress?.Report(new ProgressInfo { Label = Loc.S.ProgressConvertingChd, Percent = 0 });

                    FileConverter converter = new(AppConfig.Instance.Chdman.Compression);

                    converter.LogMessage += (_, e) => log?.Invoke(e.Message, e.Level);

                    var chdResult = await converter.ConvertFileAsync(outputPath, null, progress, null, ct);

                    if (!chdResult.Success)
                        throw new Exception(Loc.S.ErrChdConvertFailed(chdResult.Message));

                    File.Delete(outputPath);

                    break;
                }
            case RomFormat.Cci:
                {
                    progress?.Report(new ProgressInfo { Label = Loc.S.ProgressCompressingZcci, Percent = 0 });

                    await Z3dsCompressor.CompressAsync(outputPath, null, AppConfig.Instance.Azahar.CompressionMode, progress, log, ct);

                    File.Delete(outputPath);

                    break;
                }
            case RomFormat.Cia:
                {
                    progress?.Report(new ProgressInfo { Label = Loc.S.ProgressCompressingZcci, Percent = 0 });

                    await Z3dsCompressor.CompressFromCiaAsync(outputPath, null, AppConfig.Instance.Azahar.CompressionMode, progress, log, ct);

                    File.Delete(outputPath);

                    break;
                }
            case RomFormat.Gcm:
            case RomFormat.Wii:
            case RomFormat.Wbfs:
                {
                    progress?.Report(new ProgressInfo { Label = Loc.S.ProgressConvertingFormat, Percent = 0 });

                    DiscImageConverter converter = new();

                    converter.LogMessage += (_, e) => log?.Invoke(e.Message, e.Level);
                    converter.ProgressChanged += (_, e) => progress?.Report(new ProgressInfo { Label = Loc.S.ProgressConvertingFormat, Percent = e.Progress });

                    await converter.ConvertFileAsync(outputPath, null, detected.Format.ToString(), detected.OutputExtension, wiiGcCompressLevel, ct);
                    File.Delete(outputPath);

                    break;
                }
        }
    }
}