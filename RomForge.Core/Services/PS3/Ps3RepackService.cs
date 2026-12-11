using Common.Localization;
using Common.Models;
using Common.Services;
using PS3.Core.Models;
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
    private const string RepackSuffix = "_Repack";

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
        string contentId = session is Ps3PkgBrowserSession pkg ? pkg.ContentId : string.Empty;

        return new Ps3RepackEntry(path, isIso, session.Files.Sum(f => f.RawSize))
        {
            Role = Ps3TitleInfoReader.DetectRole(isIso, session is Ps3PkgBrowserSession { IsPatchPackage: true }, info),
            ContentId = contentId,
            Key = session is Ps3PkgBrowserSession keySession ? Ps3RapStore.Locate(path, contentId) ?? keySession.FindDevKlicensee() : null,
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

        var target = entry.Role == Ps3TitleRole.Update && FindBase(entries) is { IsIso: true } game ? game : entry;

        if (target is null)
            return;

        if (target.IsIso)
            Validate(target.FilePath, entry.PatchPath, entry.DisplayName, log, ct);
        else
            ValidatePkg(target.FilePath, entry.PatchPath, entry.DisplayName, log, ct);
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
            else
                SaveManifest(entry.FilePath, destFolder);

            unpacked.Add(destFolder);
        }

        return unpacked;
    }, ct);

    public static Task RebuildAsync(IReadOnlyList<string> folders, IReadOnlyList<Ps3RepackEntry> entries, string outputPath, IProgress<ProgressInfo> progress, Action<string, LogLevel> log, CancellationToken ct) => Task.Run(() =>
    {
        var isoFolders = new List<string>();
        var pkgFolders = new List<(string Folder, Ps3PkgManifest Manifest, IReadOnlyList<Ps3PkgBuildItem> Items)>();

        foreach (string folder in folders)
        {
            if (Ps3PkgManifestStore.Exists(folder))
            {
                var manifest = Ps3PkgManifestStore.Load(folder);

                if (manifest.IsBuildable)
                    pkgFolders.Add((folder, manifest, Ps3PkgItemSource.FromFolder(folder, manifest, ct)));
                else
                    log(Loc.S.ErrPs3RepackPkgUnsupportedFormat(Path.GetFileName(folder)), LogLevel.Error);
            }
            else if (Ps3IsoBuilder.LooksLikeGameFolder(folder))
                isoFolders.Add(folder);
            else
                log(Loc.S.ErrPs3RepackUnsupportedInput(Path.GetFileName(folder)), LogLevel.Error);
        }

        if (isoFolders.Count == 0 && pkgFolders.Count == 0)
            throw new InvalidDataException(Loc.S.ErrNoUnpackedData);

        var pkgUpdates = new Dictionary<string, (string Folder, IReadOnlyList<Ps3PkgBuildItem> Items)>(StringComparer.OrdinalIgnoreCase);

        foreach (var update in pkgFolders.Where(p => p.Manifest.IsPatchPackage).ToList())
        {
            var (Folder, Manifest, Items) = pkgFolders.FirstOrDefault(p => !p.Manifest.IsPatchPackage && p.Manifest.ContentId.Equals(update.Manifest.ContentId, StringComparison.OrdinalIgnoreCase));

            if (Folder is null || pkgUpdates.ContainsKey(Folder))
                continue;

            pkgUpdates[Folder] = (update.Folder, update.Items);
            pkgFolders.Remove(update);
        }

        long total = isoFolders.Sum(f => Ps3IsoBuilder.CountBytes(f, ct)) + pkgFolders.Sum(p => Ps3PkgItemSource.CountBytes(p.Items)) + pkgUpdates.Values.Sum(u => Ps3PkgItemSource.CountBytes(u.Items));
        var reporter = new ProgressReporter(string.Empty, string.Empty, total, progress);

        log(Loc.S.LogRepackStart, LogLevel.Highlight);

        foreach (string folder in isoFolders)
        {
            ct.ThrowIfCancellationRequested();

            string name = Path.GetFileName(folder);

            reporter.Label = Loc.S.ProgressRepackingFile(name);

            log(Loc.S.LogPs3RepackBuilding(name), LogLevel.Info);

            string isoPath = OutputFilePath(outputPath, name, IsoExtension);

            Ps3IsoBuilder.Build(folder, isoPath, FindPatches(name, entries), reporter.AddProgress, progress, log, ct);
        }

        foreach (var (folder, manifest, items) in pkgFolders)
        {
            ct.ThrowIfCancellationRequested();

            string name = Path.GetFileName(folder);

            reporter.Label = Loc.S.ProgressRepackingFile(name);

            log(Loc.S.LogPs3RepackBuildingPkg(name), LogLevel.Info);

            var source = FindPkgEntry(name, entries);
            var buildItems = items;
            var chain = PkgPatchChain(source);
            string? decryptKey = source?.Key;

            if (pkgUpdates.TryGetValue(folder, out var update))
            {
                string updateName = Path.GetFileName(update.Folder);
                var updateEntry = FindPkgEntry(updateName, entries);

                buildItems = MergeUpdate(items, update.Items, updateName, log);
                chain = MergedPatchChain(updateEntry, source);
                decryptKey = MergedKey(source, updateEntry);
            }

            using var patches = Ps3PkgPatchSession.Apply(buildItems, chain, source?.FilePath ?? folder, decryptKey, outputPath, progress, log, ct);

            Ps3PkgBuilder.Build(manifest, patches.Items, OutputFilePath(outputPath, name, PkgExtension), reporter.AddProgress, ct);
        }

        reporter.ForceReport();
    }, ct);

    public static Task StreamAsync(IReadOnlyList<Ps3RepackEntry> entries, string outputPath, IProgress<ProgressInfo> progress, Action<string, LogLevel> log, CancellationToken ct) => Task.Run(() =>
    {
        var isoEntries = new List<Ps3RepackEntry>();
        var pkgEntries = new List<Ps3RepackEntry>();
        bool mergeIntoIso = FindBase(entries) is { IsIso: true };
        var pkgUpdate = mergeIntoIso ? null : FindPkgUpdate(entries, log);

        foreach (var entry in entries)
        {
            if (entry.IsIso)
                isoEntries.Add(entry);
            else if (entry.Role == Ps3TitleRole.Update && (mergeIntoIso || entry == pkgUpdate))
                continue;
            else if (IsBuildablePkg(entry.FilePath))
                pkgEntries.Add(entry);
            else
                log(Loc.S.ErrPs3RepackPkgUnsupportedFormat(entry.DisplayName), LogLevel.Error);
        }

        if (isoEntries.Count == 0 && pkgEntries.Count == 0)
            throw new InvalidDataException(Loc.S.ErrAddAtLeastOneTitle);

        var reporter = new ProgressReporter(string.Empty, string.Empty, isoEntries.Sum(e => e.TotalBytes) + pkgEntries.Sum(e => e.TotalBytes) + (pkgUpdate?.TotalBytes ?? 0), progress);

        log(Loc.S.LogStreamingRepackStart, LogLevel.Highlight);

        foreach (var entry in isoEntries)
        {
            ct.ThrowIfCancellationRequested();

            string name = Path.GetFileNameWithoutExtension(entry.FilePath);

            reporter.Label = Loc.S.ProgressRepackingFile(name);

            log(Loc.S.LogPs3RepackBuilding(name), LogLevel.Info);

            string isoPath = OutputFilePath(outputPath, name, IsoExtension);

            Ps3IsoBuilder.BuildFromIso(entry.FilePath, isoPath, BuildPatchChain(entry, entries), reporter.AddProgress, progress, log, ct);
        }

        foreach (var entry in pkgEntries)
        {
            ct.ThrowIfCancellationRequested();

            string name = Path.GetFileNameWithoutExtension(entry.FilePath);

            reporter.Label = Loc.S.ProgressRepackingFile(name);

            log(Loc.S.LogPs3RepackBuildingPkg(name), LogLevel.Info);

            bool merge = pkgUpdate is not null && entry.Role == Ps3TitleRole.Base;

            using var reader = Ps3PkgReader.Open(entry.FilePath);
            using var updateReader = merge ? Ps3PkgReader.Open(pkgUpdate!.FilePath) : null;

            var items = Ps3PkgItemSource.FromReader(reader);
            var chain = PkgPatchChain(entry);
            string? decryptKey = entry.Key;

            if (updateReader is not null)
            {
                items = MergeUpdate(items, Ps3PkgItemSource.FromReader(updateReader), pkgUpdate!.DisplayName, log);
                chain = MergedPatchChain(pkgUpdate, entry);
                decryptKey = MergedKey(entry, pkgUpdate);
            }

            using var patches = Ps3PkgPatchSession.Apply(items, chain, entry.FilePath, decryptKey, outputPath, progress, log, ct);

            Ps3PkgBuilder.Build(Ps3PkgManifestStore.Create(reader), patches.Items, OutputFilePath(outputPath, name, PkgExtension), reporter.AddProgress, ct);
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

    private static List<string> FindPatches(string folderName, IReadOnlyList<Ps3RepackEntry> entries)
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

    private static List<string> BuildPatchChain(Ps3RepackEntry game, IReadOnlyList<Ps3RepackEntry> entries)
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

    private static void ValidatePkg(string pkgPath, string patchPath, string label, Action<string, LogLevel> log, CancellationToken ct)
    {
        try
        {
            using var reader = Ps3PkgReader.Open(pkgPath);

            Ps3PkgPatchSession.Validate(Ps3PkgItemSource.FromReader(reader), patchPath, label, log, ct);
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

    private static bool IsBuildablePkg(string path)
    {
        using var reader = Ps3PkgReader.Open(path);

        return Ps3PkgManifestStore.Create(reader).IsBuildable;
    }

    private static IReadOnlyList<string> PkgPatchChain(Ps3RepackEntry? entry) => string.IsNullOrEmpty(entry?.PatchPath) ? [] : [entry.PatchPath];

    private static IReadOnlyList<string> MergedPatchChain(Ps3RepackEntry? update, Ps3RepackEntry? game) => [.. new[] { update?.PatchPath, game?.PatchPath }.OfType<string>().Where(p => p.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];

    private static string? MergedKey(Ps3RepackEntry? game, Ps3RepackEntry? update) => string.IsNullOrWhiteSpace(game?.Key) ? update?.Key : game.Key;

    private static IReadOnlyList<Ps3PkgBuildItem> MergeUpdate(IReadOnlyList<Ps3PkgBuildItem> items, IReadOnlyList<Ps3PkgBuildItem> updateItems, string label, Action<string, LogLevel> log)
    {
        var merged = Ps3PkgItemMerger.Merge(items, updateItems, out int replaced);

        log(Loc.S.LogPlanReplaceDone(replaced, $" ({label})"), LogLevel.Ok);

        return merged;
    }

    private static Ps3RepackEntry? FindPkgUpdate(IReadOnlyList<Ps3RepackEntry> entries, Action<string, LogLevel> log)
    {
        var game = entries.FirstOrDefault(e => !e.IsIso && e.Role == Ps3TitleRole.Base);
        var update = entries.FirstOrDefault(e => !e.IsIso && e.Role == Ps3TitleRole.Update);

        if (game is null || update is null)
            return null;

        if (NormalizeTitleId(game.TitleId).Equals(NormalizeTitleId(update.TitleId), StringComparison.OrdinalIgnoreCase))
            return update;

        log(Loc.S.ErrPs3OverlayTitleMismatch(update.TitleId, game.TitleId), LogLevel.Error);

        return null;
    }

    private static string NormalizeTitleId(string titleId) => titleId.Replace("-", string.Empty);

    private static Ps3RepackEntry? FindPkgEntry(string folderName, IReadOnlyList<Ps3RepackEntry> entries)
    {
        foreach (var entry in entries)
        {
            if (entry.IsIso)
                continue;

            foreach (string name in new[] { SanitizeFolderName(Path.GetFileNameWithoutExtension(entry.FilePath)), entry.TitleId })
            {
                if (name.Length > 0 && (folderName.Equals(name, StringComparison.OrdinalIgnoreCase) || folderName.StartsWith(name + " (", StringComparison.OrdinalIgnoreCase)))
                    return entry;
            }
        }

        return null;
    }

    private static void SaveManifest(string pkgPath, string destFolder)
    {
        using var reader = Ps3PkgReader.Open(pkgPath);

        Ps3PkgManifestStore.Save(destFolder, Ps3PkgManifestStore.Create(reader));
    }

    private static string OutputFilePath(string outputPath, string name, string extension) => Utils.GetUniqueFilePath(Path.Combine(outputPath, SanitizeFolderName(name) + RepackSuffix + extension));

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