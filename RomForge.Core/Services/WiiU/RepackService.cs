using Common.Localization;
using Common.Models;
using Common.Services;
using Patch.Core.Services;
using RomForge.Core.Models.WiiU;
using System.Diagnostics;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WiiU.Core.Models;
using WiiU.Core.Services;

namespace RomForge.Core.Services.WiiU;

public sealed class RepackService()
{

    public static async Task<IReadOnlyList<TitleInputEntry>> PeekFileAsync(string path, string keysTxtPath, CancellationToken ct)
    {
        return await Task.Run(async () =>
        {
            var sources = UnpackService.OpenAll(path, keysTxtPath);

            try
            {
                var rows = new List<TitleInputEntry>();

                for (int i = 0; i < sources.Count; i++)
                {
                    ct.ThrowIfCancellationRequested();

                    rows.Add(await BuildRowAsync(path, keysTxtPath, isFolder: false, subTitleIndex: i, sources[i]));
                }

                return (IReadOnlyList<TitleInputEntry>)rows;
            }
            finally
            {
                foreach (var s in sources)
                    s.Dispose();
            }
        }, ct);
    }

    public static TitleInputEntry PeekFolder(string folderPath)
    {
        using ITitleSource source = WupTitleSource.LooksLikeWupFolder(folderPath) ? new WupTitleSource(folderPath) : new FolderTitleSource(folderPath);
        return BuildRowFromFolder(folderPath, source);
    }

    public static IReadOnlyList<TitleInputEntry> ScanUnpacked(string outputPath, Action<string, LogLevel>? log = null)
    {
        string unpackedRoot = Path.Combine(outputPath, "unpacked");

        if (!Directory.Exists(unpackedRoot))
            return [];

        var rows = new List<TitleInputEntry>();

        foreach (string dir in Directory.EnumerateDirectories(unpackedRoot))
        {
            try
            {
                var row = PeekFolder(dir);
                string dirName = Path.GetFileName(dir);

                if (dirName.Contains("_update", StringComparison.OrdinalIgnoreCase))
                    row.Role = TitleRole.Update;
                else if (dirName.Contains("_dlc", StringComparison.OrdinalIgnoreCase))
                    row.Role = TitleRole.Dlc;

                rows.Add(row);
            }
            catch (Exception ex)
            {
                log?.Invoke(Loc.S.LogFolderReadFailed(dir, ex.Message), LogLevel.Error); 
            }
        }

        return rows;
    }

    private static async Task<TitleInputEntry> BuildRowAsync(string path, string keysTxtPath, bool isFolder, int subTitleIndex, ITitleSource source)
    {
        var paths = source.EnumerateFiles().ToList();
        int fileCount = paths.Count;
        long totalBytes = paths.Sum(p => source.GetFileSize(p));
        string? titleName = null;
        ImageSource? icon = null;

        try
        {
            var meta = await MetadataExtractor.Extract(path, keysTxtPath);

            if (meta is not null)
            {
                titleName = meta.Title;

                if (meta.Image is { Length: > 0 } pngBytes)
                    icon = TryLoadIcon(pngBytes);
            }
        }
        catch { }

        return new TitleInputEntry(path, source.TitleIdHex)
        {
            IsFolder = isFolder,
            SubTitleIndex = subTitleIndex,
            TitleVersion = source.TitleVersion,
            FileCount = fileCount,
            TotalBytes = totalBytes,
            TitleName = titleName,
            Icon = icon,
        };
    }

    private static TitleInputEntry BuildRowFromFolder(string folderPath, ITitleSource source)
    {
        var paths = source.EnumerateFiles().ToList();
        int fileCount = paths.Count;
        long totalBytes = paths.Sum(p => source.GetFileSize(p));
        string? titleName = null;
        ImageSource? icon = null;

        try
        {
            var meta = source is WupTitleSource ? MetadataExtractor.ExtractFromTitleSource(source) : MetadataExtractor.ExtractFromFolder(folderPath);

            if (meta is not null)
            {
                titleName = meta.Title;

                if (meta.Image is { Length: > 0 } pngBytes)
                    icon = TryLoadIcon(pngBytes);
            }
        }
        catch { }

        return new TitleInputEntry(folderPath, source.TitleIdHex)
        {
            IsFolder = true,
            SubTitleIndex = 0,
            TitleVersion = source.TitleVersion,
            FileCount = fileCount,
            TotalBytes = totalBytes,
            TitleName = titleName,
            Icon = icon,
        };
    }

    private static BitmapImage? TryLoadIcon(byte[] pngBytes)
    {
        try
        {
            return pngBytes.ToBitmapImage();
        }
        catch
        {
            return null;
        }
    }

    public static ITitleSource ReopenSource(TitleInputEntry entry, string keysTxtPath)
    {
        if (entry.IsFolder)
            return WupTitleSource.LooksLikeWupFolder(entry.FilePath) ? new WupTitleSource(entry.FilePath) : new FolderTitleSource(entry.FilePath);

        var sources = UnpackService.OpenAll(entry.FilePath, keysTxtPath);

        for (int i = 0; i < sources.Count; i++)
            if (i != entry.SubTitleIndex)
                sources[i].Dispose();

        return sources[entry.SubTitleIndex];
    }

    public static (List<WupFileEntry> Files, IDisposable? PatchZipHandle) BuildFileEntries(ITitleSource source, string? patchPath, Action<string, LogLevel>? log = null, CancellationToken ct = default)
    {
        var result = new List<WupFileEntry>();
        var sourceFiles = new HashSet<string>(source.EnumerateFiles(), StringComparer.Ordinal);
        PatchSession? patch = patchPath is null ? null : PatchSession.Open(patchPath, WiiURepackService.PatchAnchors, sourceFiles, log, ct: ct);

        foreach (string relPath in sourceFiles)
        {
            string capturedRelPath = relPath;
            ITitleSource capturedSource = source;

            if (patch is not null && patch.Plan.TryGetOverwrite(relPath, out var overwriteRef))
            {
                log?.Invoke(Loc.S.LogReplacedArrow(overwriteRef.DisplayName, relPath), LogLevel.Ok);
                result.Add(new WupFileEntry(relPath, overwriteRef.OpenRead, overwriteRef.Length));
                continue;
            }

            if (patch is not null && patch.Plan.IsPatched(relPath))
            {
                byte[] patchedData = patch.ApplyPatches(relPath, () => capturedSource.OpenRead(capturedRelPath), capturedSource.GetFileSize(capturedRelPath), log, CancellationToken.None);

                result.Add(new WupFileEntry(relPath, () => new MemoryStream(patchedData, writable: false), patchedData.Length));
                continue;
            }

            result.Add(new WupFileEntry(relPath, () => capturedSource.OpenRead(capturedRelPath), capturedSource.GetFileSize(capturedRelPath)));
        }

        return (result, patch);
    }

    public static async Task UnpackAsync(IReadOnlyList<TitleInputEntry> entries, string keysTxtPath, string outputPath, IProgress<ProgressInfo>? progress = null, Action<string, LogLevel>? log = null, CancellationToken ct = default)
    {
        await Task.Run(() =>
        {
            string unpackedRoot = Path.Combine(outputPath, "unpacked");
            var sw = Stopwatch.StartNew();

            log?.Invoke(Loc.S.LogUnpackStart, LogLevel.Highlight);

            long grandTotal = entries.Sum(e => e.TotalBytes);
            long offset = 0;

            foreach (var entry in entries)
            {
                ct.ThrowIfCancellationRequested();

                using var source = ReopenSource(entry, keysTxtPath);

                log?.Invoke(Loc.S.LogUnpackingTitle(entry.Kind, source.TitleIdHex, source.TitleVersion), LogLevel.Info);

                string roleSuffix = entry.Role switch
                {
                    TitleRole.Update => "_update",
                    TitleRole.Dlc => "_dlc",
                    _ => string.Empty,
                };

                string destFolder = Utils.GetUniqueFilePath(Path.Combine(unpackedRoot, $"{source.TitleIdHex}_v{source.TitleVersion}{roleSuffix}"));

                Directory.CreateDirectory(destFolder);

                long entryOffset = offset;

                source.ExtractTo(destFolder,
                    onProgress: (done, total, filePath) =>
                    {
                        ct.ThrowIfCancellationRequested();

                        long overall = Math.Min(entryOffset + done, grandTotal);

                        progress?.Report(new ProgressInfo
                        {
                            Percent = grandTotal > 0 ? (int)(overall * 100.0 / grandTotal) : 100,
                            Label = $"[{entry.Kind}] {filePath}",
                            TimeInfo = Loc.S.ProgressElapsed(sw.Elapsed.ToString(@"mm\:ss")),
                            Speed = string.Empty,
                        });
                    },
                    ct: ct);

                offset += entry.TotalBytes;
            }
        }, ct);
    }

    public static async Task RepackAsync(IReadOnlyList<TitleInputEntry> entries, string keysTxtPath, string outputPath, RepackOutputFormat format, IProgress<ProgressInfo>? progress = null, Action<string, LogLevel>? log = null, CancellationToken ct = default)
    {
        if (entries.Count == 0)
            throw new InvalidOperationException(Loc.S.ErrNoTitlesToPack);

        await Task.Run(() =>
        {
            Directory.CreateDirectory(outputPath);

            var sources = entries.Select(e => ReopenSource(e, keysTxtPath)).ToList();

            log?.Invoke(Loc.S.LogRepackStart, LogLevel.Highlight);

            try
            {
                var repackEntries = new List<RepackEntry>();

                for (int i = 0; i < entries.Count; i++)
                    repackEntries.Add(new RepackEntry(sources[i], entries[i].PatchPath, TitleIdHexOverride: entries[i].RoleCorrectedTitleIdHex));

                if (format == RepackOutputFormat.Wup)
                {
                    RepackToWup(repackEntries, sources, entries, outputPath, progress, log, ct);
                    return;
                }

                string fileName = BuildWuaFileName(entries);
                string outputWuaPath = Utils.GetUniqueFilePath(Path.Combine(outputPath, $"{fileName}.wua"));
                var sw = Stopwatch.StartNew();

                try
                {
                    WiiURepackService.RepackMultiple(repackEntries, outputWuaPath,
                        onProgress: (done, total, path) =>
                        {
                            progress?.Report(new ProgressInfo
                            {
                                Percent = total > 0 ? (int)(done * 100.0 / total) : 100,
                                Label = path,
                                TimeInfo = Loc.S.ProgressElapsed(sw.Elapsed.ToString(@"mm\:ss")),
                                Speed = string.Empty,
                            });
                        },
                        log: log,
                        ct: ct);
                    log?.Invoke(Loc.S.LogDone(outputWuaPath), LogLevel.Ok);
                }
                catch
                {
                    if (File.Exists(outputWuaPath))
                    {
                        try
                        {
                            File.Delete(outputWuaPath);
                        }
                        catch { }
                    }

                    throw;
                }
            }
            finally
            {
                foreach (var s in sources)
                    s.Dispose();
            }
        }, ct);
    }

    private static string BuildWuaFileName(IReadOnlyList<TitleInputEntry> entries)
    {
        var baseEntry = entries.FirstOrDefault(e => e.Role != TitleRole.Update && e.Role != TitleRole.Dlc) ?? entries[0];
        string titleName = baseEntry.TitleName ?? baseEntry.DisplayName;
        string titleIdHex = baseEntry.TitleIdHex;
        int baseCount = entries.Count(e => e.Role != TitleRole.Update && e.Role != TitleRole.Dlc);
        int updateCount = entries.Count(e => e.Role == TitleRole.Update);
        int dlcCount = entries.Count(e => e.Role == TitleRole.Dlc);
        var parts = new List<string>();

        if (baseCount > 0)
            parts.Add(baseCount > 1 ? $"{baseCount}B" : "B");

        if (updateCount > 0)
            parts.Add(updateCount > 1 ? $"{updateCount}U" : "U");

        if (dlcCount > 0)
            parts.Add(dlcCount > 1 ? $"{dlcCount}D" : "D");

        string comp = string.Join("+", parts);
        string safeName = Utils.SafeFileName(titleName);

        return $"{safeName} [{titleIdHex}] ({comp})";
    }

    private static void RepackToWup(List<RepackEntry> repackEntries, List<ITitleSource> sources, IReadOnlyList<TitleInputEntry> entries, string outputPath, IProgress<ProgressInfo>? progress, Action<string, LogLevel>? log, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        long grandTotal = entries.Sum(e => e.TotalBytes);
        long offset = 0;

        for (int i = 0; i < sources.Count; i++)
        {
            ct.ThrowIfCancellationRequested();

            var source = sources[i];
            long entryTotal = entries[i].TotalBytes;
            long entryOffset = offset;
            string? patchPath = repackEntries[i].PatchFolder;
            var (files, patchZipHandle) = BuildFileEntries(source, patchPath, log, ct);
            using var _ = patchZipHandle;
            ulong titleId = entries[i].GetRoleCorrectedTitleId();
            ushort titleVersion = (ushort)source.TitleVersion;
            var folderName = BuildWupFolderName(entries[i]);
            string wupFolder = Utils.GetUniqueFolderPath(Path.Combine(outputPath, $"{folderName}"));

            log?.Invoke(Loc.S.LogPackagingToWup(i + 1, sources.Count, wupFolder), LogLevel.Info);

            try
            {
                WupPacker.Pack(wupFolder, titleId, titleVersion, files,
                    onProgress: (done, total, label) =>
                    {
                        double fraction = total > 0 ? (double)done / total : 1.0;
                        long overall = entryOffset + (long)(fraction * entryTotal);

                        progress?.Report(new ProgressInfo
                        {
                            Percent = grandTotal > 0 ? (int)(overall * 100.0 / grandTotal) : 100,
                            Label = $"[{i + 1}/{sources.Count}] {label}",
                            TimeInfo = Loc.S.ProgressElapsed(sw.Elapsed.ToString(@"mm\:ss")),
                            Speed = string.Empty,
                        });
                    },
                    ct: ct);
            }
            catch
            {
                if (Directory.Exists(wupFolder))
                {
                    try
                    {
                        Directory.Delete(wupFolder, true);
                    }
                    catch { }
                }
                throw;
            }

            offset += entryTotal;

            progress?.Report(new ProgressInfo
            {
                Percent = grandTotal > 0 ? (int)(offset * 100.0 / grandTotal) : 100,
                Label = Loc.S.ProgressWupCreated(titleId.ToString("x16"), titleVersion),
                TimeInfo = string.Empty,
                Speed = string.Empty,
            });
            log?.Invoke(Loc.S.LogDone(wupFolder), LogLevel.Ok);
        }
    }

    private static string BuildWupFolderName(TitleInputEntry entry)
    {
        string safeName = Utils.SafeFileName(entry.TitleName ?? entry.DisplayName);
        string titleIdHex = entry.TitleIdHex.ToUpper();
        string roleTag = entry.Role switch
        {
            TitleRole.Update => "Update",
            TitleRole.Dlc => "DLC",
            _ => "Game"
        };

        return $"{safeName} [{roleTag}] [{titleIdHex}]";
    }
}