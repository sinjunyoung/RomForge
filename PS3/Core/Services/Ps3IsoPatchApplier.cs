using Common.Localization;
using Common.Models;
using Patch.Core.Models;
using Patch.Core.Services;
using PS3.Core.Models;

namespace PS3.Core.Services;

public sealed class Ps3IsoPatchApplier : IDisposable
{
    private readonly PatchSource _source;

    private Ps3IsoPatchApplier(PatchSource source) => _source = source;

    public static Ps3IsoPatchApplier? Apply(Ps3IsoNode root, IPs3IsoSource source, string? patchPath, Ps3PatchSourceCache cache, IProgress<ProgressInfo>? progress, Action<string, LogLevel>? log, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(patchPath))
            return null;

        var applier = new Ps3IsoPatchApplier(PatchSource.Open(patchPath, Ps3IsoPatchPlanner.Anchors, true, ct));

        try
        {
            applier.Run(root, source, cache, progress, log, ct);
            return applier;
        }
        catch
        {
            applier.Dispose();
            throw;
        }
    }

    public void Dispose() => _source.Dispose();

    private void Run(Ps3IsoNode root, IPs3IsoSource source, Ps3PatchSourceCache cache, IProgress<ProgressInfo>? progress, Action<string, LogLevel>? log, CancellationToken ct)
    {
        var plan = Ps3IsoPatchPlanner.Build(_source.Index, root);

        plan.LogSummary(log);

        foreach (var (key, node) in plan.Targets)
        {
            ct.ThrowIfCancellationRequested();

            if (plan.Overwrites.TryGetValue(key, out var overwrite))
            {
                log?.Invoke(Loc.S.LogReplacedArrow(overwrite.DisplayName, node.RelativePath), LogLevel.Ok);
                node.Replace(overwrite.OpenRead, overwrite.Length);
                continue;
            }

            if (!plan.Patches.TryGetValue(key, out var patches))
                continue;

            ApplyPatches(key, node, patches, source, cache, progress, log, ct);
        }

        foreach (var (path, file) in plan.Additions)
        {
            ct.ThrowIfCancellationRequested();

            Ps3IsoNodeAdder.Add(root, path).Replace(file.OpenRead, file.Length);
        }
    }

    private static void ApplyPatches(string key, Ps3IsoNode node, IReadOnlyList<PlannedPatch> patches, IPs3IsoSource source, Ps3PatchSourceCache cache, IProgress<ProgressInfo>? progress, Action<string, LogLevel>? log, CancellationToken ct)
    {
        var openSource = cache.Prepare(Ps3IsoNodeContent.OpenerOf(node, source), node.Size, progress, ct);
        long sourceLength = node.Size;

        foreach (var patch in patches)
        {
            ct.ThrowIfCancellationRequested();

            var patched = PatchStreamApplier.ApplyAsync(openSource, sourceLength, patch, key, progress, log, ct).GetAwaiter().GetResult();

            if (patched is null)
                continue;

            log?.Invoke(Loc.S.LogPatchDoneDetail(patch.File.DisplayName, key, sourceLength.ToString("N0"), patched.Length.ToString("N0")), LogLevel.Info);

            node.Replace(patched.Open, patched.Length);

            return;
        }
    }
}