using Common.Localization;
using Common.Models;
using Patch.Core.Models;
using Patch.Core.Services;
using PS3.Core.Crypto;
using PS3.Core.IO;
using PS3.Core.Models;

namespace PS3.Core.Services;

public sealed class Ps3PkgPatchSession : IDisposable
{
    private const string ParamSfoName = "PARAM.SFO";
    private const uint TypeMask = 0xFF;
    private const uint RawFileType = 3;
    private const uint NewFileFlags = 0x80000003;

    private readonly List<IDisposable> _sources = [];

    public IReadOnlyList<Ps3PkgBuildItem> Items { get; private set; } = [];

    public static Ps3PkgPatchSession Apply(IReadOnlyList<Ps3PkgBuildItem> items, IReadOnlyList<string> patchPaths, string rapSearchPath, Action<string, LogLevel>? log, CancellationToken ct)
    {
        var session = new Ps3PkgPatchSession { Items = items };

        try
        {
            foreach (string path in patchPaths)
            {
                ct.ThrowIfCancellationRequested();

                session.Items = session.ApplyOne(session.Items, path, rapSearchPath, log, ct);
            }

            return session;
        }
        catch
        {
            session.Dispose();
            throw;
        }
    }

    public static void Validate(IReadOnlyList<Ps3PkgBuildItem> items, string patchPath, string label, Action<string, LogLevel>? log, CancellationToken ct)
    {
        using var source = PatchSource.Open(patchPath, Ps3IsoPatchPlanner.Anchors, true, ct);

        log?.Invoke(Loc.S.LogPatchInfoRead(source.Index.Entries.Count), LogLevel.Info);
        Ps3IsoPatchPlanner.Build(source.Index, BuildTree(items, out _)).LogSummary(log, label);
    }

    public void Dispose()
    {
        foreach (var source in _sources)
            source.Dispose();
    }

    private IReadOnlyList<Ps3PkgBuildItem> ApplyOne(IReadOnlyList<Ps3PkgBuildItem> items, string patchPath, string rapSearchPath, Action<string, LogLevel>? log, CancellationToken ct)
    {
        var source = PatchSource.Open(patchPath, Ps3IsoPatchPlanner.Anchors, true, ct);

        _sources.Add(source);

        var root = BuildTree(items, out var indexes);
        var plan = Ps3IsoPatchPlanner.Build(source.Index, root);
        var result = items.ToList();

        plan.LogSummary(log);

        foreach (var (key, node) in plan.Targets)
        {
            ct.ThrowIfCancellationRequested();

            if (!indexes.TryGetValue(node, out int index))
                continue;

            var item = result[index];

            if (plan.Overwrites.TryGetValue(key, out var overwrite))
            {
                log?.Invoke(Loc.S.LogReplacedArrow(overwrite.DisplayName, item.Path), LogLevel.Ok);
                result[index] = item with { Size = overwrite.Length, Open = overwrite.OpenRead, Flags = IsEncrypted(overwrite.OpenRead) ? item.Flags : AsRaw(item.Flags) };
                continue;
            }

            if (plan.Patches.TryGetValue(key, out var patches) && TryPatch(item, patches, rapSearchPath, log, ct) is { } patched)
                result[index] = patched;
        }

        if (plan.Additions.Count > 0)
            AddFiles(result, plan.Additions, ct);

        return result;
    }

    private static Ps3PkgBuildItem? TryPatch(Ps3PkgBuildItem item, IReadOnlyList<PlannedPatch> patches, string rapSearchPath, Action<string, LogLevel>? log, CancellationToken ct)
    {
        if (Run(item, item.Open!, item.Size, patches, log, ct) is { } patched)
            return item with { Size = patched.Length, Open = patched.Open };

        if (OpenDecrypted(item, rapSearchPath) is not { } decrypted)
            return null;

        log?.Invoke(Loc.S.LogPs3PkgPatchDecrypted(item.Path), LogLevel.Info);

        if (Run(item, decrypted.Open, decrypted.Length, patches, log, ct) is { } patchedPlain)
            return item with { Size = patchedPlain.Length, Open = patchedPlain.Open, Flags = AsRaw(item.Flags) };

        return null;
    }

    private static PatchedContent? Run(Ps3PkgBuildItem item, Func<Stream> open, long length, IReadOnlyList<PlannedPatch> patches, Action<string, LogLevel>? log, CancellationToken ct)
    {
        foreach (var patch in patches)
        {
            ct.ThrowIfCancellationRequested();

            var patched = PatchStreamApplier.ApplyAsync(open, length, patch, item.Path, null, log, ct).GetAwaiter().GetResult();

            if (patched is null)
                continue;

            log?.Invoke(Loc.S.LogPatchDoneDetail(patch.File.DisplayName, item.Path, length.ToString("N0"), patched.Length.ToString("N0")), LogLevel.Info);

            return patched;
        }

        return null;
    }

    private static (Func<Stream> Open, long Length)? OpenDecrypted(Ps3PkgBuildItem item, string rapSearchPath)
    {
        if (item.Size < Ps3EdatHeader.HeaderSize)
            return null;

        var buffer = new byte[Ps3EdatHeader.HeaderSize];

        using (var stream = item.Open!())
            stream.ReadExactly(buffer);

        if (Ps3EdatHeader.Parse(buffer) is not { } header || !header.IsSupported(item.Size))
            return null;

        var rap = header.NeedsRap ? Ps3RapStore.Find(rapSearchPath, header.ContentId) : null;

        if (Ps3EdatKeyResolver.Resolve(header, rap) is not { } key)
            return null;

        return (() => new Ps3EdatStream(item.Open!(), header, key), header.FileSize);
    }

    private static bool IsEncrypted(Func<Stream> open)
    {
        var buffer = new byte[Ps3EdatHeader.HeaderSize];

        using var stream = open();

        int read = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);

        return Ps3EdatHeader.Parse(buffer.AsSpan(0, read)) is not null;
    }

    private static uint AsRaw(uint flags) => (flags & ~TypeMask) | RawFileType;

    private static void AddFiles(List<Ps3PkgBuildItem> items, IReadOnlyDictionary<string, PatchFileRef> additions, CancellationToken ct)
    {
        string namePrefix = Ps3PkgItemSource.FindPrefix(items);
        string titlePrefix = TitlePrefixOf(items);
        var known = new HashSet<string>(items.Select(i => i.Path), StringComparer.OrdinalIgnoreCase);
        string gamePrefix = Ps3IsoBuilder.GameFolderName + "/";

        foreach (var (path, file) in additions)
        {
            ct.ThrowIfCancellationRequested();

            string relative = titlePrefix + (path.StartsWith(gamePrefix, StringComparison.OrdinalIgnoreCase) ? path[gamePrefix.Length..] : path);

            if (!known.Add(relative))
                continue;

            Ps3PkgItemSource.AddMissingDirectories(relative, namePrefix, known, items);
            items.Add(new Ps3PkgBuildItem(namePrefix + relative, relative, NewFileFlags, file.Length, file.OpenRead));
        }
    }

    private static Ps3IsoNode BuildTree(IReadOnlyList<Ps3PkgBuildItem> items, out Dictionary<Ps3IsoNode, int> indexes)
    {
        var root = new Ps3IsoNode(string.Empty, string.Empty, true, 0, DateTime.UtcNow, null);
        string titlePrefix = TitlePrefixOf(items);

        indexes = [];

        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];

            if (item.IsDirectory || item.Path.Length <= titlePrefix.Length || !item.Path.StartsWith(titlePrefix, StringComparison.OrdinalIgnoreCase))
                continue;

            var node = Ps3IsoNodeAdder.Add(root, item.Path[titlePrefix.Length..]);

            node.Replace(item.Open!, item.Size);
            indexes.TryAdd(node, i);
        }

        return root;
    }

    private static string TitlePrefixOf(IReadOnlyList<Ps3PkgBuildItem> items)
    {
        foreach (var item in items)
        {
            if (!item.IsDirectory && item.Path.EndsWith("/" + ParamSfoName, StringComparison.OrdinalIgnoreCase))
                return item.Path[..^ParamSfoName.Length];
        }

        return string.Empty;
    }
}