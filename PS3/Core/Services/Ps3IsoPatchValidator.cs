using Common.Localization;
using Common.Models;
using Common.Services;
using Patch.Core.Services;
using PS3.Core.Models;

namespace PS3.Core.Services;

public static class Ps3IsoPatchValidator
{
    private const string IsoFormatName = "PS3 ISO";

    public static void Validate(string isoPath, string patchPath, string label, Action<string, LogLevel>? log, CancellationToken ct)
    {
        using var reader = IsoReader.Open(new FileStream(isoPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 1024, FileOptions.RandomAccess), IsoFormatName, true);
        var root = Ps3IsoTreeScanner.ScanImage(reader, ct);

        if (Ps3IsoPatchSession.IsPackage(patchPath))
        {
            ValidatePackage(root, new Ps3IsoImageSource(reader), patchPath, log, ct);
            return;
        }

        using var source = PatchSource.OpenListing(patchPath, Ps3IsoPatchPlanner.Anchors, true, ct);

        log?.Invoke(Loc.S.LogPatchInfoRead(source.Index.Entries.Count), LogLevel.Info);
        Ps3IsoPatchPlanner.Build(source.Index, root).LogSummary(log, label);
    }

    private static void ValidatePackage(Ps3IsoNode root, IPs3IsoSource source, string patchPath, Action<string, LogLevel>? log, CancellationToken ct)
    {
        using var pkg = Ps3PkgReader.Open(patchPath);

        var plan = Ps3PkgOverlayPlanner.Plan(pkg, root, source, ct);

        if (plan.TitleMismatch)
        {
            log?.Invoke(Loc.S.ErrPs3OverlayTitleMismatch(plan.PkgTitleId, plan.IsoTitleId), LogLevel.Error);
            return;
        }

        log?.Invoke(Loc.S.LogPatchInfoRead(plan.Items.Count), LogLevel.Info);

        if (plan.Items.Count == 0 && plan.UpdatedSfo is null)
        {
            log?.Invoke(Loc.S.LogPatchTargetMissing, LogLevel.Error);
            return;
        }

        log?.Invoke(Loc.S.LogPlanReplaceDone(plan.ReplacedCount, string.Empty), LogLevel.Info);

        if (plan.AddedCount > 0)
            log?.Invoke(Loc.S.LogPs3OverlayAdded(plan.AddedCount), LogLevel.Info);

        if (plan.UpdatedSfo is not null)
            log?.Invoke(Loc.S.LogPs3OverlaySfoUpdated(plan.OldVersion, plan.NewVersion), LogLevel.Info);
    }
}