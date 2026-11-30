using Common.Localization;
using Common.Models;
using Common.Services;
using Patch.Core.Enums;
using Patch.Core.Services;
using System.IO.Compression;
using Vita.Core.Models;
using Vita.Core.TitleRules;
using Patch.Core.Models;

namespace Vita.Core.Services;

internal static class PatchShared
{
    private const int ProgressChunkSize = 4 * 1024 * 1024;

    private const long MaxPatchSourceSize = 0x7FFFFFC7;

    private static readonly string[] AppLayoutDirs = ["app", "rePatch"];

    private static readonly string[] AddcontLayoutDirs = ["addcont", "reAddcont"];

    private const int MaxLayoutWrapperDepth = 2;

    public static async Task<T> RunWithItemsAsync<T>(List<BatchSourceEntry> entries, Action<string, LogLevel> log, Func<List<SourceItem>, Task<T>> run)
    {
        var (items, ownedAccessors) = LoadItems(entries, log);

        try
        {
            return await run(items);
        }
        finally
        {
            foreach (var accessor in ownedAccessors)
                accessor.Dispose();
        }
    }

    public static (List<SourceItem> Items, List<ISourceAccessor> OwnedAccessors) LoadItems(List<BatchSourceEntry> entries, Action<string, LogLevel> log)
    {
        var ownedAccessors = new List<ISourceAccessor>();
        var items = new List<SourceItem>();
        var appSourceByTitle = new Dictionary<string, (ISourceAccessor Accessor, string SourcePath)>(StringComparer.OrdinalIgnoreCase);
        var orderedEntries = entries.OrderBy(GetEntrySortRank).ToList();

        void AddItem(ContentCategory category, string titleId, string? contentIdSuffix, string sourcePath, ISourceAccessor accessor, string? patchPath)
        {
            items.Add(new SourceItem
            {
                Category = category,
                TitleId = titleId,
                ContentIdSuffix = contentIdSuffix,
                SourcePath = sourcePath,
                Accessor = accessor,
                PatchPathOverride = patchPath
            });

            if (category == ContentCategory.App)
                appSourceByTitle[titleId] = (accessor, sourcePath);
        }

        try
        {
            foreach (var entry in orderedEntries)
            {
                if (entry.Kind == SourceKind.Pkg)
                {
                    if (entry.Probe is null)
                        throw new InvalidOperationException(Loc.S.ErrVitaPkgProbeMissing(entry.Path));

                    ISourceAccessor accessor;

                    if (entry.Probe.Category == ContentCategory.Patch && string.IsNullOrWhiteSpace(entry.License) && appSourceByTitle.TryGetValue(entry.Probe.TitleId!, out var appSource))
                    {
                        string appWorkBinRel = $"{appSource.SourcePath}/sce_sys/package/work.bin";
                        var appLicense = WorkBinReader.Read(appSource.Accessor, appWorkBinRel);

                        accessor = new PkgSourceAccessor(entry.Path, appLicense.Klicensee);

                        log(Loc.S.LogVitaPatchSharesAppLicense(entry.Probe.TitleId), LogLevel.Info);
                    }
                    else
                        accessor = new PkgSourceAccessor(entry.Path, entry.License);

                    ownedAccessors.Add(accessor);
                    AddItem(entry.Probe.Category, entry.Probe.TitleId!, entry.Probe.ContentIdSuffix, string.Empty, accessor, entry.PatchPath);
                }
                else
                {
                    var accessor = SourceAccessorFactory.Open(entry.Path!);

                    ownedAccessors.Add(accessor);

                    if (entry.ItemSourcePath != null)
                    {
                        var itemCategory = entry.ItemCategory ?? throw new InvalidOperationException(Loc.S.ErrVitaItemCategoryMissing(entry.Path));
                        var itemTitleId = entry.ItemTitleId ?? throw new InvalidOperationException(Loc.S.ErrVitaItemTitleIdMissing(entry.Path));

                        AddItem(itemCategory, itemTitleId, entry.ItemContentIdSuffix, entry.ItemSourcePath, accessor, entry.PatchPath);
                    }
                    else
                    {
                        foreach (var discovered in SourcePreparer.DiscoverItems(accessor))
                            AddItem(discovered.Category, discovered.TitleId!, discovered.ContentIdSuffix, discovered.SourcePath!, accessor, entry.PatchPath);
                    }
                }
            }
        }
        catch
        {
            foreach (var owned in ownedAccessors)
                owned.Dispose();
            throw;
        }

        return (items, ownedAccessors);
    }

    public static List<MergeGroup> BuildGroups(List<SourceItem> items, string defaultPatchPath, Dictionary<string, PatchContext> patchContexts, OutputTarget target, Action<string, LogLevel> log, PatchTargetResolver? targetResolver, PatchMatchOptions? matchOptions, CancellationToken ct)
    {
        var baseGroups = BuildBaseGroups(items, log, ct);
        var addcontPathsByTitle = baseGroups.Where(g => g.Category == ContentCategory.Addcont).ToLookup(g => g.TitleId, g => g.Index.Keys, StringComparer.OrdinalIgnoreCase);

        return [.. baseGroups.Select(g => CreateGroup(g.Category, g.TitleId, g.ContentIdSuffix, g.PatchPathOverride ?? defaultPatchPath, g.Index, g.Owners, patchContexts, target, targetResolver, matchOptions, g.Category == ContentCategory.App ? [.. addcontPathsByTitle[g.TitleId].SelectMany(keys => keys)] : null, log))];
    }

    internal static List<BaseGroup> BuildBaseGroups(List<SourceItem> items, Action<string, LogLevel> log, CancellationToken ct)
    {
        var appByTitle = IndexByTitle(items, ContentCategory.App);
        var patchByTitle = IndexByTitle(items, ContentCategory.Patch);
        var addcontItems = items.Where(i => i.Category == ContentCategory.Addcont).ToList();
        var titleIds = appByTitle.Keys.Union(patchByTitle.Keys, StringComparer.OrdinalIgnoreCase).ToList();
        var groups = new List<BaseGroup>();

        foreach (var titleId in titleIds)
        {
            ct.ThrowIfCancellationRequested();
            appByTitle.TryGetValue(titleId, out var appItem);
            patchByTitle.TryGetValue(titleId, out var patchItem);

            (ISourceAccessor Accessor, string Rel)? appWorkBinFallback = appItem?.Accessor != null ? (appItem.Accessor, $"{appItem.SourcePath}/sce_sys/package/work.bin") : null;
            var appOwner = appItem != null ? BuildOwnerContext(appItem, null, log) : null;
            var patchOwner = patchItem != null ? BuildOwnerContext(patchItem, appWorkBinFallback, log) : null;
            var owners = new List<OwnerContext>();

            if (appOwner != null)
                owners.Add(appOwner);

            if (patchOwner != null)
                owners.Add(patchOwner);

            if (owners.Count == 0)
                continue;

            groups.Add(new BaseGroup
            {
                Category = ContentCategory.App,
                TitleId = titleId,
                PatchPathOverride = patchItem?.PatchPathOverride ?? appItem?.PatchPathOverride,
                Index = BuildPatchAppIndex(appOwner, patchOwner),
                Owners = owners
            });
        }

        foreach (var addcontItem in addcontItems)
        {
            ct.ThrowIfCancellationRequested();

            var owner = BuildOwnerContext(addcontItem, null, log);

            if (owner is null)
                continue;

            groups.Add(new BaseGroup
            {
                Category = ContentCategory.Addcont,
                TitleId = addcontItem.TitleId,
                ContentIdSuffix = addcontItem.ContentIdSuffix,
                PatchPathOverride = addcontItem.PatchPathOverride,
                Index = BuildPatchAppIndex(owner, null),
                Owners = [owner]
            });
        }

        return groups;
    }

    private static Dictionary<string, SourceItem> IndexByTitle(List<SourceItem> items, ContentCategory category)
    {
        var map = new Dictionary<string, SourceItem>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in items)
        {
            if (item.Category == category)
                map[item.TitleId] = item;
        }

        return map;
    }

    private static MergeGroup CreateGroup(ContentCategory category, string titleId, string? contentIdSuffix, string patchPackagePath, Dictionary<string, PatchAppEntry> index, List<OwnerContext> owners, Dictionary<string, PatchContext> patchContexts, OutputTarget target, PatchTargetResolver? targetResolver, PatchMatchOptions? matchOptions, IReadOnlyCollection<string>? siblingPaths, Action<string, LogLevel> log)
    {
        var patchCtx = GetPatchContext(patchContexts, patchPackagePath);
        var targets = BuildTargets(index, patchCtx, category, titleId, contentIdSuffix, target, targetResolver, matchOptions, siblingPaths, log);
        return new MergeGroup { Category = category, TitleId = titleId, ContentIdSuffix = contentIdSuffix, PatchCtx = patchCtx, Index = index, Targets = targets, Owners = owners };
    }

    public static string BuildEntryPath(string prefix, MergeGroup group, string relativePath) => BuildEntryPath(prefix, group.Category, group.TitleId, group.ContentIdSuffix, relativePath);

    public static string BuildEntryPath(string prefix, ContentCategory? category, string? titleId, string? contentIdSuffix, string relativePath)
        => category == ContentCategory.Addcont ? ToSafeEntryPath($"{prefix}/{titleId}/{contentIdSuffix}/{relativePath}") : ToSafeEntryPath($"{prefix}/{titleId}/{relativePath}");

    private static string ToSafeEntryPath(string path)
    {
        string normalized = NormalizeZipPath(path);

        if (normalized.Split('/').Contains(".."))
            throw new InvalidDataException(Loc.S.ErrPathNotAllowed(path));

        return normalized;
    }

    private static int GetEntrySortRank(BatchSourceEntry entry)
    {
        var category = entry.Kind == SourceKind.Pkg ? entry.Probe?.Category : entry.ItemCategory;

        return category switch
        {
            ContentCategory.App => 0,
            ContentCategory.Patch => 1,
            ContentCategory.Addcont => 2,
            _ => 3
        };
    }

    public static PatchContext GetPatchContext(Dictionary<string, PatchContext> cache, string patchPath)
    {
        if (cache.TryGetValue(patchPath, out var existing))
            return existing;

        var accessor = SourceAccessorFactory.Open(patchPath);
        var ctx = new PatchContext { Accessor = accessor, Files = [.. accessor.EnumerateAllFiles().Select(raw => new PatchContainerFile(NormalizeZipPath(raw), raw))] };

        cache[patchPath] = ctx;

        return ctx;
    }

    private static PatchFileIndex BuildPatchIndex(PatchContext ctx, ContentCategory category, string titleId, string? contentIdSuffix, OutputTarget target, IReadOnlyCollection<string> targetPaths)
    {
        bool isAddcont = category == ContentCategory.Addcont;
        var files = TitleRuleRegistry.RewritePatchFiles(titleId, category, ctx.Files, ctx.Accessor, targetPaths);
        var layoutRoots = FindLayoutRoots(files, GetLayoutDirs(isAddcont, target), titleId, isAddcont ? contentIdSuffix : null);
        var rawByRelative = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        var claimedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (string layoutRoot in layoutRoots)
        {
            var rootKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var file in files)
            {
                if (!file.Path.StartsWith(layoutRoot, StringComparison.OrdinalIgnoreCase))
                    continue;

                string relative = file.Path[layoutRoot.Length..];
                string logicalKey = ToLogicalKey(relative);

                if (claimedKeys.Contains(logicalKey))
                    continue;

                if (rawByRelative.TryAdd(relative, file.Raw))
                    rootKeys.Add(logicalKey);
            }

            claimedKeys.UnionWith(rootKeys);
        }

        if (!isAddcont)
        {
            foreach (var file in files)
            {
                if (!IsLayoutPath(file.Path))
                    rawByRelative.TryAdd(file.Path, file.Raw);
            }
        }

        var index = PatchFileIndex.Build(rawByRelative.Keys, relative => CreatePatchFileRef(ctx.Accessor, rawByRelative[relative]));

        if (isAddcont)
        {
            var flatFiles = files.Where(f => !IsLayoutPath(f.Path, AddcontLayoutDirs) && !layoutRoots.Any(root => f.Path.StartsWith(root, StringComparison.OrdinalIgnoreCase))).ToList();
            var rawByPath = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (var file in flatFiles)
                rawByPath.TryAdd(file.Path, file.Raw);

            foreach (var entry in PatchFileIndex.Build(rawByPath.Keys, path => CreatePatchFileRef(ctx.Accessor, rawByPath[path])).Entries.Where(e => e.Kind == PatchFileKind.BinaryPatch))
                index.Entries.Add(entry with { RelativeDir = PatchFileIndex.LooseOnlyDir });
        }

        return index;
    }

    private static string[] GetLayoutDirs(bool isAddcont, OutputTarget target)
    {
        string[] dirs = isAddcont ? AddcontLayoutDirs : AppLayoutDirs;
        return target == OutputTarget.Retail ? [dirs[1], dirs[0]] : dirs;
    }

    private static bool IsPatchFileName(string relativePath) => PatchFileIndex.PatchExtensions.Contains(Path.GetExtension(relativePath), StringComparer.OrdinalIgnoreCase);

    private static string ToLogicalKey(string relativePath) => IsPatchFileName(relativePath) ? relativePath[..^Path.GetExtension(relativePath).Length] : relativePath;

    private static List<string> FindLayoutRoots(IReadOnlyList<PatchContainerFile> files, string[] layoutDirs, string titleId, string? contentIdSuffix)
    {
        string tail = string.IsNullOrEmpty(contentIdSuffix) ? titleId : $"{titleId}/{contentIdSuffix}";
        var roots = new List<string>();

        foreach (string layoutDir in layoutDirs)
        {
            string pattern = $"{layoutDir}/{tail}/";
            string? best = null;
            int bestDepth = int.MaxValue;

            foreach (var file in files)
            {
                for (int i = 0; i < file.Path.Length; i++)
                {
                    if (i > 0 && file.Path[i - 1] != '/')
                        continue;

                    if (!string.Equals(file.Path.AsSpan(i, Math.Min(pattern.Length, file.Path.Length - i)).ToString(), pattern, StringComparison.OrdinalIgnoreCase))
                        continue;

                    int depth = file.Path.Take(i).Count(c => c == '/');

                    if (depth > MaxLayoutWrapperDepth)
                        break;

                    string candidate = file.Path[..(i + pattern.Length)];

                    if (depth < bestDepth || (depth == bestDepth && string.CompareOrdinal(candidate, best) < 0))
                    {
                        bestDepth = depth;
                        best = candidate;
                    }

                    break;
                }
            }

            if (best != null)
                roots.Add(best);
        }

        return roots;
    }

    private static bool IsLayoutPath(string path) => IsLayoutPath(path, [.. AppLayoutDirs, .. AddcontLayoutDirs]);

    private static bool IsLayoutPath(string path, string[] layoutDirs)
    {
        string[] segments = path.Split('/');

        for (int i = 0; i <= MaxLayoutWrapperDepth && i + 2 < segments.Length; i++)
        {
            if (layoutDirs.Contains(segments[i], StringComparer.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private static PatchFileRef CreatePatchFileRef(ISourceAccessor accessor, string rawPath) => PatchFileRef.FromStream(() => accessor.OpenRead(rawPath), accessor.GetFileSize(rawPath), Path.GetFileName(NormalizePath(rawPath)));

    public static (ISourceAccessor Accessor, string Rel)? ResolveWorkBin(ISourceAccessor source, SourceItem item, (ISourceAccessor Accessor, string Rel)? fallback)
    {
        string workBinRel = $"{item.SourcePath}/sce_sys/package/work.bin";

        if (source.FileExists(workBinRel))
            return (source, workBinRel);

        if (fallback is { } fb && fb.Accessor.FileExists(fb.Rel))
            return fb;

        return null;
    }

    public static string NormalizePath(string path) => path.Replace('\\', '/');

    public static string NormalizeZipPath(string path)
    {
        string normalized = NormalizePath(path);

        while (normalized.Contains("//"))
            normalized = normalized.Replace("//", "/");

        return normalized.Trim('/');
    }

    public static OwnerContext? BuildOwnerContext(SourceItem item, (ISourceAccessor Accessor, string Rel)? fallbackWorkBin, Action<string, LogLevel> log)
    {
        var accessor = item.Accessor ?? throw new InvalidOperationException(Loc.S.ErrVitaSourceAccessorMissing);
        var workBin = ResolveWorkBin(accessor, item, fallbackWorkBin);

        if (workBin is null)
        {
            log(Loc.S.LogVitaWorkBinMissingSkipped(item.Category, item.TitleId), LogLevel.Error);
            return null;
        }

        try
        {
            var license = WorkBinReader.Read(workBin.Value.Accessor, workBin.Value.Rel);
            var table = NoNpDrmDecryptor.ParseFileTable(accessor, item.SourcePath);
            return new OwnerContext { Item = item, Table = table, License = license, WorkBinAccessor = workBin.Value.Accessor, WorkBinRelativePath = workBin.Value.Rel };
        }
        catch (Exception ex)
        {
            log(Loc.S.LogVitaFileListCheckFailed(item.Category, item.TitleId, ex.Message), LogLevel.Error);
            return null;
        }
    }

    public static List<(string RelativePath, long Size)> GetAllOwnedFiles(OwnerContext owner)
    {
        var sizeByPath = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in owner.Table.Entries)
        {
            if (entry.Type.IsDirectory())
                continue;

            string relativePath = NormalizePath(entry.RelativePath ?? entry.Name);

            sizeByPath[relativePath] = entry.Size;
        }

        string prefix = string.IsNullOrEmpty(owner.Item.SourcePath) ? string.Empty : NormalizePath(owner.Item.SourcePath).TrimEnd('/') + "/";

        foreach (var rawPath in owner.Item.Accessor!.EnumerateAllFiles())
        {
            string normalized = NormalizePath(rawPath);

            if (prefix.Length > 0)
            {
                if (!normalized.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    continue;

                normalized = normalized[prefix.Length..];
            }

            if (!sizeByPath.ContainsKey(normalized))
                sizeByPath[normalized] = owner.Item.Accessor!.GetFileSize(rawPath);
        }

        return [.. sizeByPath.Select(kv => (kv.Key, kv.Value))];
    }

    public static Dictionary<string, PatchAppEntry> BuildPatchAppIndex(OwnerContext? appOwner, OwnerContext? patchOwner)
    {
        var index = new Dictionary<string, PatchAppEntry>(StringComparer.OrdinalIgnoreCase);

        if (appOwner != null)
            AddOwnerToIndex(index, appOwner);

        if (patchOwner != null)
            AddOwnerToIndex(index, patchOwner);

        return index;
    }

    private static void AddOwnerToIndex(Dictionary<string, PatchAppEntry> index, OwnerContext owner)
    {
        for (int i = 0; i < owner.Table.Entries.Count; i++)
        {
            var entry = owner.Table.Entries[i];

            if (entry.Type.IsDirectory())
                continue;

            string relativePath = NormalizePath(entry.RelativePath ?? entry.Name);

            index[relativePath] = new PatchAppEntry { Owner = owner, EntryIndex = i };
        }
    }

    internal static PatchPlan BuildPlan(PatchContext patchCtx, ContentCategory category, string titleId, string? contentIdSuffix, OutputTarget target, IReadOnlyCollection<string> relativePaths, PatchTargetResolver? targetResolver = null, PatchMatchOptions? matchOptions = null, IReadOnlyCollection<string>? siblingPaths = null, Action<string, LogLevel>? log = null)
    {
        var patchIndex = PatchWrapperStripper.Strip(BuildPatchIndex(patchCtx, category, titleId, contentIdSuffix, target, relativePaths), relativePaths);
        var options = (matchOptions ?? PatchMatchOptions.Empty).WithNameStrips(PatchNameStrips.Patterns);
        var plan = PatchPlan.Build(patchIndex, relativePaths, StringComparer.OrdinalIgnoreCase, null, options);

        foreach (var match in plan.ExplicitMatches)
            log?.Invoke(Loc.S.LogPlanExplicitTarget(match.Patch, match.Target), LogLevel.Info);

        if (targetResolver == null || plan.UnmatchedPatches.Count == 0)
            return plan;

        var manualTargets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var candidatePaths = relativePaths.Order(StringComparer.OrdinalIgnoreCase).ToList();
        var unmatchedPatches = siblingPaths is { Count: > 0 } ? [.. plan.UnmatchedPatches.Where(u => !PatchPlan.MatchesLoosely(u.Entry, siblingPaths, options))] : plan.UnmatchedPatches;

        if (unmatchedPatches.Count == 0)
            return plan;

        var selections = targetResolver(new PatchTargetRequest(titleId, category, contentIdSuffix, [.. unmatchedPatches.Select(u => u.Entry.File.DisplayName)], candidatePaths));

        for (int i = 0; i < unmatchedPatches.Count && i < selections.Count; i++)
        {
            string? selected = selections[i];

            if (!string.IsNullOrEmpty(selected))
                manualTargets[unmatchedPatches[i].Key] = selected;
        }

        return manualTargets.Count == 0 ? plan : PatchPlan.Build(patchIndex, relativePaths, StringComparer.OrdinalIgnoreCase, manualTargets, options);
    }

    public static List<PatchTarget> BuildTargets(Dictionary<string, PatchAppEntry> patchAppIndex, PatchContext patchCtx, ContentCategory category, string titleId, string? contentIdSuffix, OutputTarget target, PatchTargetResolver? targetResolver = null, PatchMatchOptions? matchOptions = null, IReadOnlyCollection<string>? siblingPaths = null, Action<string, LogLevel>? log = null)
    {
        var plan = BuildPlan(patchCtx, category, titleId, contentIdSuffix, target, patchAppIndex.Keys, targetResolver, matchOptions, siblingPaths, log);
        var targets = new List<PatchTarget>();

        foreach (var (relativePath, appEntry) in patchAppIndex)
        {
            if (plan.TryGetOverwrite(relativePath, out var overwrite))
            {
                targets.Add(new PatchTarget
                {
                    RelativePath = relativePath,
                    Kind = PatchTargetKind.Overwrite,
                    Source = appEntry,
                    OverwriteFile = overwrite,
                    EstimatedSize = overwrite.Length
                });
            }
            else if (plan.IsPatched(relativePath))
            {
                targets.Add(new PatchTarget
                {
                    RelativePath = relativePath,
                    Kind = PatchTargetKind.Patch,
                    Source = appEntry,
                    Patches = plan.GetPatches(relativePath),
                    EstimatedSize = appEntry.FileEntry.Size
                });
            }
        }

        return targets;
    }

    public static bool RequiresStreaming(PatchTarget target)
    {
        if (target.Kind == PatchTargetKind.Overwrite)
            return target.OverwriteFile is { Length: > MaxPatchSourceSize };

        return target.Source is { } source && source.FileEntry.Size > MaxPatchSourceSize;
    }

    internal static async Task<StreamedPatchResult?> ResolveTargetStreamAsync(PatchTarget target, string tempDirectory, Action<long> onBytes, Action<string, LogLevel> log, CancellationToken ct)
    {
        if (target.Kind == PatchTargetKind.Overwrite)
        {
            var overwrite = target.OverwriteFile ?? throw new InvalidOperationException(Loc.S.ErrVitaOverwriteFileInfoMissing);

            onBytes(overwrite.Length);

            return new StreamedPatchResult(new Patch.Core.Models.PatchedContent(overwrite.Length, overwrite.OpenRead), null);
        }

        var appEntry = target.Source ?? throw new InvalidOperationException(Loc.S.ErrVitaPatchSourceInfoMissing);
        var owner = appEntry.Owner;
        var entry = appEntry.FileEntry;

        Directory.CreateDirectory(tempDirectory);

        string tempPath = Path.Combine(tempDirectory, $"vf_{Guid.NewGuid():N}.src");

        try
        {
            await Task.Run(() =>
            {
                using var temp = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920);

                NoNpDrmDecryptor.DecryptEntryTo(owner.Item.Accessor!, owner.Item.SourcePath, owner.License.Klicensee, entry, owner.Table.UnicvEntries[appEntry.EntryIndex], owner.Table.FilesSalt, temp, delta =>
                {
                    ct.ThrowIfCancellationRequested();

                    onBytes(delta);
                });
            }, ct);

            long length = new FileInfo(tempPath).Length;

            foreach (var patch in target.Patches)
            {
                ct.ThrowIfCancellationRequested();

                var content = await PatchStreamApplier.ApplyAsync(() => new FileStream(tempPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, FileOptions.SequentialScan), length, patch, target.RelativePath, null, log, ct);

                if (content is not null)
                    return new StreamedPatchResult(content, tempPath);

                if (patch.Strict)
                    throw new InvalidOperationException(patch.File.DisplayName);
            }
        }
        catch
        {
            DeleteTempQuietly(tempPath);

            throw;
        }

        DeleteTempQuietly(tempPath);

        return null;
    }

    private static void DeleteTempQuietly(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch { }
    }

    public static async Task CopyStreamWithProgressAsync(Stream source, Stream destination, long length, long estimatedSize, ProgressReporter reporter, CancellationToken ct)
    {
        var buffer = new byte[ProgressChunkSize];
        long copied = 0;
        long reported = 0;
        int read;

        while ((read = await source.ReadAsync(buffer, ct)) > 0)
        {
            await destination.WriteAsync(buffer.AsMemory(0, read), ct);

            copied += read;

            long target = length > 0 ? (long)((double)copied / length * estimatedSize) : estimatedSize;

            if (target > reported)
            {
                reporter.AddProgress(target - reported);

                reported = target;
            }
        }

        if (reported < estimatedSize)
            reporter.AddProgress(estimatedSize - reported);
    }

    public static async Task<byte[]?> ResolveTargetBytesAsync(PatchTarget target, Action<string, LogLevel> log, CancellationToken ct)
    {
        if (target.Kind == PatchTargetKind.Overwrite)
            return await (target.OverwriteFile ?? throw new InvalidOperationException(Loc.S.ErrVitaOverwriteFileInfoMissing)).ReadSmallFileBytesAsync(ct);

        var appEntry = target.Source ?? throw new InvalidOperationException(Loc.S.ErrVitaPatchSourceInfoMissing);
        var owner = appEntry.Owner;
        var entry = appEntry.FileEntry;

        if (entry.Size > MaxPatchSourceSize)
            throw new NotSupportedException(Loc.S.ErrVitaFileTooLargeForPatch(target.RelativePath, entry.Size));

        byte[] sourceBytes = NoNpDrmDecryptor.DecryptEntry(owner.Item.Accessor!, owner.Item.SourcePath, owner.License.Klicensee, entry, owner.Table.UnicvEntries[appEntry.EntryIndex], owner.Table.FilesSalt);
        sourceBytes = TitleRuleRegistry.RewriteSource(owner.Item.TitleId, target.RelativePath, sourceBytes, owner);

        return await ApplyTargetAsync(target, sourceBytes, log, ct);
    }

    internal static async Task<byte[]?> ApplyTargetAsync(PatchTarget target, byte[] sourceBytes, Action<string, LogLevel> log, CancellationToken ct)
    {
        var (data, applied) = await PatchApplier.ApplyPatchesAsync(target.RelativePath, target.Patches, sourceBytes, log, ct);
        return applied ? data : null;
    }

    public static async Task WriteEntryWithProgressAsync(ZipArchiveEntry zipEntry, byte[] data, long estimatedSize, ProgressReporter reporter, CancellationToken ct)
    {
        using var entryStream = zipEntry.Open();

        await WriteStreamWithProgressAsync(entryStream, data, estimatedSize, reporter, ct);
    }

    public static async Task WriteStreamWithProgressAsync(Stream stream, byte[] data, long estimatedSize, ProgressReporter reporter, CancellationToken ct)
    {
        if (data.Length == 0)
        {
            reporter.AddProgress(estimatedSize);
            return;
        }

        int offset = 0;
        long reported = 0;

        while (offset < data.Length)
        {
            int size = Math.Min(ProgressChunkSize, data.Length - offset);

            await stream.WriteAsync(data.AsMemory(offset, size), ct);

            offset += size;

            long target = (long)((double)offset / data.Length * estimatedSize);

            if (target != reported)
                reporter.AddProgress(target - reported);

            reported = target;
        }
    }

    public static (string EntryPath, byte[] Data)? BuildLicenseEntry(OwnerContext owner)
    {
        if (!WorkBinReader.TryGetTitleIdFromContentId(owner.License.ContentId, out string licenseTitleId))
            return null;

        return (ToSafeEntryPath($"license/{licenseTitleId}/{owner.License.ContentId}.rif"), owner.WorkBinAccessor.ReadAllBytes(owner.WorkBinRelativePath));
    }

    public static void WriteLicenseEntry(ZipArchive zip, HashSet<string> writtenEntries, OwnerContext owner)
    {
        if (BuildLicenseEntry(owner) is not { } license)
            return;

        if (!writtenEntries.Add(license.EntryPath))
            return;

        var licenseEntry = zip.CreateEntry(license.EntryPath, CompressionLevel.NoCompression);
        using var es = licenseEntry.Open();

        es.Write(license.Data);
    }

    public static void WriteLicenseEntry(IDecryptSink sink, HashSet<string> writtenEntries, OwnerContext owner)
    {
        if (BuildLicenseEntry(owner) is not { } license)
            return;

        if (!writtenEntries.Add(license.EntryPath))
            return;

        using var stream = sink.Open(license.EntryPath);

        stream.Write(license.Data);
    }

    public static string GetPatchedPrefix(ContentCategory? category, OutputTarget target) => (category, target) switch
    {
        (ContentCategory.App, OutputTarget.Emu) => "app",
        (ContentCategory.Patch, OutputTarget.Emu) => "app",
        (ContentCategory.Addcont, OutputTarget.Emu) => "addcont",
        (ContentCategory.App, OutputTarget.Retail) => "rePatch",
        (ContentCategory.Patch, OutputTarget.Retail) => "rePatch",
        (ContentCategory.Addcont, OutputTarget.Retail) => "reAddcont",
        _ => throw new NotSupportedException()
    };

    public static string GetBasePrefix(ContentCategory? category) => category == ContentCategory.Addcont ? "addcont" : "app";

    public static string GetRetailBaseFolder(ContentCategory? category) => category switch
    {
        ContentCategory.App => "app",
        ContentCategory.Patch => "patch",
        ContentCategory.Addcont => "addcont",
        _ => throw new NotSupportedException()
    };
}