using CHD.Core.Services;
using Common.Localization;
using Common.Models;
using System.IO;
using System.Text.RegularExpressions;

namespace RomForge.Core.Services.Patch;

public partial class BinTrackCopier(Action<string, LogLevel>? log)
{
    [GeneratedRegex(@"FILE\s+""([^""]+)""\s+BINARY", RegexOptions.IgnoreCase)]
    private static partial Regex CueFileBinaryRegex();

    public async Task<string?> CopyBinTracksAsync(string? sourcePath, string outputDir, string outputPath, List<string> copiedTrackPaths, bool moveInsteadOfCopy = false, IProgress<ProgressInfo>? progress = null, CancellationToken ct = default)
    {
        if (sourcePath == null)
            throw new NullReferenceException();

        string[] cueCandidates = Directory.GetFiles(Path.GetDirectoryName(sourcePath) ?? throw new NullReferenceException(), "*.cue");
        string? cuePath = null;
        IReadOnlyList<string>? referencedBins = null;

        foreach (var candidate in cueCandidates)
        {
            var bins = ConversionSource.ParseBinsFromCue(candidate);

            if (bins.Any(b => string.Equals(Path.GetFileName(b), Path.GetFileName(sourcePath), StringComparison.OrdinalIgnoreCase)))
            {
                cuePath = candidate;
                referencedBins = bins;
                break;
            }
        }

        if (cuePath is null || referencedBins is null)
        {
            log?.Invoke(Loc.S.LogCueNotFoundNotCdImage, LogLevel.Error);
            return null;
        }

        var sourceDir = Path.GetDirectoryName(cuePath)!;
        string sourceMainFileName = Path.GetFileName(sourcePath);
        var binsToCopy = referencedBins.Where(b => !string.Equals(Path.GetFileName(b), sourceMainFileName, StringComparison.OrdinalIgnoreCase)).ToList();
        int trackIndex = 0;

        foreach (var binName in binsToCopy)
        {
            ct.ThrowIfCancellationRequested();

            trackIndex++;

            string sourceBinPath = Path.Combine(sourceDir, Path.GetFileName(binName));
            string targetBinPath = Path.Combine(outputDir, Path.GetFileName(binName));

            if (string.Equals(Path.GetFullPath(sourceBinPath), Path.GetFullPath(targetBinPath), StringComparison.OrdinalIgnoreCase))
                continue;

            if (!File.Exists(sourceBinPath))
            {
                log?.Invoke(Loc.S.LogMultiTrackFileNotFound(Path.GetFileName(sourceBinPath)), LogLevel.Error);
                return null;
            }

            progress?.Report(new ProgressInfo { Label = Loc.S.ProgressCopyingTrack(trackIndex, binsToCopy.Count), Percent = binsToCopy.Count > 0 ? trackIndex * 100 / binsToCopy.Count : 100 });

            if (moveInsteadOfCopy)
                File.Move(sourceBinPath, targetBinPath, true);
            else
                File.Copy(sourceBinPath, targetBinPath, true);

            copiedTrackPaths.Add(targetBinPath);
        }

        string newBinFileName = Path.GetFileName(outputPath);
        string outputCuePath = Path.Combine(outputDir, Path.ChangeExtension(newBinFileName, ".cue"));

        try
        {
            string cueContent = await File.ReadAllTextAsync(cuePath, ct).ConfigureAwait(false);
            string updatedCueContent = CueFileBinaryRegex().Replace(cueContent, m =>            
            {
                string referencedFileName = Path.GetFileName(m.Groups[1].Value);
                return string.Equals(referencedFileName, sourceMainFileName, StringComparison.OrdinalIgnoreCase) ? $"FILE \"{newBinFileName}\" BINARY" : m.Value;
            });

            await File.WriteAllTextAsync(outputCuePath, updatedCueContent, ct).ConfigureAwait(false);
            return outputCuePath;
        }
        catch (Exception ex)
        {
            log?.Invoke(Loc.S.LogCueProcessError(ex.Message), LogLevel.Error);
            return null;
        }
    }
}