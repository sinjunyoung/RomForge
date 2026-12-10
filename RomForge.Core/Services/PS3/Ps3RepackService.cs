using Common.Localization;
using Common.Models;
using Common.Services;
using PS3.Core.Services;
using RomForge.Core.Models.PS3;
using RomForge.Core.Services.Browser;
using System.IO;

namespace RomForge.Core.Services.PS3;

public static class Ps3RepackService
{
    private const string IsoFormatName = "PS3 ISO";
    private const string IsoExtension = ".iso";
    private const string PkgExtension = ".pkg";
    private const string UnpackedFolderName = "unpacked";

    public static bool IsSupportedExtension(string path)
    {
        string extension = Path.GetExtension(path);
        return extension.Equals(IsoExtension, StringComparison.OrdinalIgnoreCase) || extension.Equals(PkgExtension, StringComparison.OrdinalIgnoreCase);
    }

    public static string GetUnpackedRoot(string outputPath) => Path.Combine(outputPath, UnpackedFolderName);

    public static IReadOnlyList<string> ScanUnpacked(string outputPath)
    {
        string unpackedRoot = GetUnpackedRoot(outputPath);
        return Directory.Exists(unpackedRoot) ? [.. Directory.EnumerateDirectories(unpackedRoot).OrderBy(p => p, StringComparer.OrdinalIgnoreCase)] : [];
    }

    public static Task<Ps3RepackEntry> PeekAsync(string path, CancellationToken ct) => Task.Run(() =>
    {
        ct.ThrowIfCancellationRequested();

        bool isIso = IsIso(path);
        using var session = OpenSession(path, isIso);
        var info = Ps3TitleInfoReader.Read(session);

        return new Ps3RepackEntry(path, isIso, session.Files.Sum(f => f.RawSize))
        {
            Role = Ps3TitleInfoReader.DetectRole(isIso, info),
            ContentId = session is Ps3PkgBrowserSession pkg ? pkg.ContentId : string.Empty,
            TitleId = info.TitleId ?? string.Empty,
            TitleName = info.TitleName,
            Version = info.Version ?? string.Empty,
            Icon = info.IconData?.ToBitmapImage()
        };
    }, ct);

    public static Task ValidatePatchAsync(Ps3RepackEntry entry, IReadOnlyList<Ps3RepackEntry> entries, Action<string, LogLevel> log, CancellationToken ct) => Task.Run(() =>
    {
        if (string.IsNullOrEmpty(entry.PatchPath))
            return;

        var target = entry.Role == Ps3TitleRole.Update ? FindBase(entries) : entry;

        if (target is null)
            return;

        if (!target.IsIso)
        {
            log(Loc.S.ErrPs3RepackPkgBuildUnsupported(target.DisplayName), LogLevel.Warning);
            return;
        }

        Validate(target.FilePath, entry.PatchPath, entry.DisplayName, log, ct);
    }, ct);

    public static Task ValidateUpdateAsync(IReadOnlyList<Ps3RepackEntry> entries, Action<string, LogLevel> log, CancellationToken ct) => Task.Run(() =>
    {
        var update = entries.FirstOrDefault(e => e.Role == Ps3TitleRole.Update);

        if (FindBase(entries) is not { IsIso: true } game || update is null)
            return;

        Validate(game.FilePath, update.FilePath, update.DisplayName, log, ct);
    }, ct);

    public static Task<IReadOnlyList<string>> UnpackAsync(IReadOnlyList<Ps3RepackEntry> entries, string outputPath, IProgress<ProgressInfo> progress, Action<string, LogLevel> log, CancellationToken ct) => Task.Run<IReadOnlyList<string>>(() =>
    {
        string unpackedRoot = GetUnpackedRoot(outputPath);
        var unpacked = new List<string>();

        log(Loc.S.LogUnpackStart, LogLevel.Highlight);

        foreach (var entry in entries)
        {
            ct.ThrowIfCancellationRequested();

            log(Loc.S.LogPs3RepackUnpacking(entry.DisplayName), LogLevel.Info);

            using var session = OpenSession(entry.FilePath, entry.IsIso);
            string rootName = SanitizeFolderName(session.RootName ?? Path.GetFileNameWithoutExtension(entry.FilePath));
            string destFolder = Utils.GetUniqueFilePath(Path.Combine(unpackedRoot, rootName));
            var jobs = BrowserFileSaver.PlanFolder(session.Files, string.Empty, destFolder);

            EnsureInside(destFolder, jobs);
            Directory.CreateDirectory(destFolder);
            BrowserFileSaver.Write(session, jobs, false, progress, ct);

            if (session is IsoBrowserSession isoSession)
                CreateDirectories(destFolder, isoSession.Directories);

            unpacked.Add(destFolder);
        }

        return unpacked;
    }, ct);

    public static Task RebuildAsync(IReadOnlyList<string> folders, IReadOnlyList<Ps3RepackEntry> entries, string outputPath, IProgress<ProgressInfo> progress, Action<string, LogLevel> log, CancellationToken ct) => Task.Run(() =>
    {
        var isoFolders = new List<string>();

        foreach (string folder in folders)
        {
            if (Ps3IsoBuilder.LooksLikeGameFolder(folder))
                isoFolders.Add(folder);
            else
                log(Loc.S.ErrPs3RepackPkgBuildUnsupported(Path.GetFileName(folder)), LogLevel.Error);
        }

        if (isoFolders.Count == 0)
            throw new InvalidDataException(Loc.S.ErrNoUnpackedData);

        long total = isoFolders.Sum(f => Ps3IsoBuilder.CountBytes(f, ct));
        var reporter = new ProgressReporter(string.Empty, string.Empty, total, progress);

        log(Loc.S.LogRepackStart, LogLevel.Highlight);

        foreach (string folder in isoFolders)
        {
            ct.ThrowIfCancellationRequested();

            string name = Path.GetFileName(folder);

            reporter.Label = Loc.S.ProgressRepackingFile(name);

            log(Loc.S.LogPs3RepackBuilding(name), LogLevel.Info);

            string isoPath = Utils.GetUniqueFilePath(Path.Combine(outputPath, SanitizeFolderName(name) + IsoExtension));

            Ps3IsoBuilder.Build(folder, isoPath, FindPatches(name, entries), reporter.AddProgress, log, ct);
        }

        reporter.ForceReport();
    }, ct);

    public static Task StreamAsync(IReadOnlyList<Ps3RepackEntry> entries, string outputPath, IProgress<ProgressInfo> progress, Action<string, LogLevel> log, CancellationToken ct) => Task.Run(() =>
    {
        var isoEntries = new List<Ps3RepackEntry>();

        foreach (var entry in entries)
        {
            if (entry.IsIso)
                isoEntries.Add(entry);
            else if (entry.Role != Ps3TitleRole.Update)
                log(Loc.S.ErrPs3RepackPkgBuildUnsupported(entry.DisplayName), LogLevel.Error);
        }

        if (isoEntries.Count == 0)
            throw new InvalidDataException(Loc.S.ErrAddAtLeastOneTitle);

        var reporter = new ProgressReporter(string.Empty, string.Empty, isoEntries.Sum(e => e.TotalBytes), progress);

        log(Loc.S.LogStreamingRepackStart, LogLevel.Highlight);

        foreach (var entry in isoEntries)
        {
            ct.ThrowIfCancellationRequested();

            string name = Path.GetFileNameWithoutExtension(entry.FilePath);

            reporter.Label = Loc.S.ProgressRepackingFile(name);

            log(Loc.S.LogPs3RepackBuilding(name), LogLevel.Info);

            string isoPath = Utils.GetUniqueFilePath(Path.Combine(outputPath, SanitizeFolderName(name) + IsoExtension));

            Ps3IsoBuilder.BuildFromIso(entry.FilePath, isoPath, BuildPatchChain(entry, entries), reporter.AddProgress, log, ct);
        }

        reporter.ForceReport();
    }, ct);

    private static void Validate(string isoPath, string patchPath, string label, Action<string, LogLevel> log, CancellationToken ct)
    {
        try
        {
            Ps3IsoPatchValidator.Validate(isoPath, patchPath, label, log, ct);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            log(Loc.S.LogPatchReadFailed(ex.Message), LogLevel.Error);
        }
    }

    private static Ps3RepackEntry? FindBase(IReadOnlyList<Ps3RepackEntry> entries) => entries.FirstOrDefault(e => e.Role == Ps3TitleRole.Base);

    private static IReadOnlyList<string> FindPatches(string folderName, IReadOnlyList<Ps3RepackEntry> entries)
    {
        foreach (var entry in entries)
        {
            if (!entry.IsIso)
                continue;

            string name = SanitizeFolderName(Path.GetFileNameWithoutExtension(entry.FilePath));

            if (folderName.Equals(name, StringComparison.OrdinalIgnoreCase) || folderName.StartsWith(name + " (", StringComparison.OrdinalIgnoreCase))
                return BuildPatchChain(entry, entries);
        }

        return [];
    }

    private static IReadOnlyList<string> BuildPatchChain(Ps3RepackEntry game, IReadOnlyList<Ps3RepackEntry> entries)
    {
        var chain = new List<string>();

        if (entries.FirstOrDefault(e => e.Role == Ps3TitleRole.Update) is { } update)
        {
            chain.Add(update.FilePath);

            if (!string.IsNullOrEmpty(update.PatchPath))
                chain.Add(update.PatchPath);
        }

        if (!string.IsNullOrEmpty(game.PatchPath))
            chain.Add(game.PatchPath);

        return chain;
    }

    private static bool IsIso(string path) => Path.GetExtension(path).Equals(IsoExtension, StringComparison.OrdinalIgnoreCase);

    private static IBrowserSession OpenSession(string path, bool isIso) => isIso ? IsoBrowserSession.Open(path, IsoFormatName, true) : Ps3PkgBrowserSession.Open(path);

    private static string SanitizeFolderName(string name)
    {
        string cleaned = string.Concat(name.Select(c => Array.IndexOf(Path.GetInvalidFileNameChars(), c) >= 0 ? '_' : c)).Trim();
        return cleaned.Length == 0 ? "ps3" : cleaned;
    }

    private static void CreateDirectories(string destFolder, IReadOnlyList<string> directories)
    {
        string root = Path.GetFullPath(destFolder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

        foreach (string directory in directories)
        {
            string full = Path.GetFullPath(Path.Combine(destFolder, directory.Replace('/', Path.DirectorySeparatorChar)));

            if (!(full + Path.DirectorySeparatorChar).StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(directory);

            Directory.CreateDirectory(full);
        }
    }

    private static void EnsureInside(string destFolder, IReadOnlyList<(BrowserFile File, string Destination)> jobs)
    {
        string root = Path.GetFullPath(destFolder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

        foreach (var (file, destination) in jobs)
        {
            if (!Path.GetFullPath(destination).StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(file.Path);
        }
    }
}