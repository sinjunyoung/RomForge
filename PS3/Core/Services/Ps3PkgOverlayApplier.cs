using Common.Localization;
using Common.Models;
using PS3.Core.IO;
using PS3.Core.Models;

namespace PS3.Core.Services;

public sealed class Ps3PkgOverlayApplier : IDisposable
{
    private readonly Ps3PkgReader _reader;

    private Ps3PkgOverlayApplier(Ps3PkgReader reader) => _reader = reader;

    public static Ps3PkgOverlayApplier Apply(Ps3IsoNode root, IPs3IsoSource source, string pkgPath, Action<string, LogLevel>? log, CancellationToken ct)
    {
        var applier = new Ps3PkgOverlayApplier(Ps3PkgReader.Open(pkgPath));

        try
        {
            applier.Run(root, source, log, ct);
            return applier;
        }
        catch
        {
            applier.Dispose();
            throw;
        }
    }

    public void Dispose() => _reader.Dispose();

    private void Run(Ps3IsoNode root, IPs3IsoSource source, Action<string, LogLevel>? log, CancellationToken ct)
    {
        var plan = Ps3PkgOverlayPlanner.Plan(_reader, root, source, ct);

        if (plan.TitleMismatch)
            throw new InvalidDataException(Loc.S.ErrPs3OverlayTitleMismatch(plan.PkgTitleId, plan.IsoTitleId));

        log?.Invoke(Loc.S.LogPatchInfoRead(plan.Items.Count), LogLevel.Info);

        if (plan.Items.Count == 0 && plan.UpdatedSfo is null)
        {
            log?.Invoke(Loc.S.LogPatchTargetMissing, LogLevel.Error);
            return;
        }

        int added = 0;

        foreach (var item in plan.Items)
        {
            ct.ThrowIfCancellationRequested();

            var entry = item.Entry;
            var target = item.Target;

            if (target is null)
            {
                target = Ps3IsoNodeAdder.Add(root, item.TargetPath);
                added++;
            }
            else
                log?.Invoke(Loc.S.LogReplacedArrow(entry.Path, target.RelativePath), LogLevel.Ok);

            target.Replace(() => new Ps3PkgEntryStream(_reader, entry), entry.Size);
        }

        log?.Invoke(Loc.S.LogPlanReplaceDone(plan.ReplacedCount, string.Empty), LogLevel.Info);

        if (added > 0)
            log?.Invoke(Loc.S.LogPs3OverlayAdded(added), LogLevel.Info);

        if (plan.UpdatedSfo is { } sfo && plan.IsoSfoNode is { } sfoNode)
        {
            sfoNode.Replace(() => new MemoryStream(sfo, false), sfo.Length);
            log?.Invoke(Loc.S.LogPs3OverlaySfoUpdated(plan.OldVersion, plan.NewVersion), LogLevel.Info);
        }
    }
}