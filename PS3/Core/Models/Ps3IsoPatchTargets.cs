using Common.Localization;
using Common.Models;
using Patch.Core.Models;
using Patch.Core.Services;

namespace PS3.Core.Models;

public sealed record Ps3IsoPatchTargets(IReadOnlyDictionary<string, PatchFileRef> Overwrites, IReadOnlyDictionary<string, IReadOnlyList<PlannedPatch>> Patches, IReadOnlyDictionary<string, PatchFileRef> Additions, int ExactCount, int LooseCount, IReadOnlyDictionary<string, Ps3IsoNode> Targets)
{
    public bool HasAnyMatch => Overwrites.Count > 0 || Patches.Count > 0 || Additions.Count > 0;

    public void LogSummary(Action<string, LogLevel>? log, string? label = null)
    {
        if (log is null)
            return;

        string suffix = string.IsNullOrEmpty(label) ? string.Empty : $" ({label})";

        if (!HasAnyMatch)
        {
            log(Loc.S.LogPatchTargetMissing + suffix, LogLevel.Error);
            return;
        }

        if (Overwrites.Count > 0)
            log(Loc.S.LogPlanReplaceDone(Overwrites.Count, suffix), LogLevel.Ok);

        if (ExactCount > 0)
            log(Loc.S.LogPlanPatchDone(ExactCount, suffix), LogLevel.Ok);

        if (LooseCount > 0)
            log(Loc.S.LogPlanLooseCandidates(LooseCount, suffix), LogLevel.Info);

        if (Additions.Count > 0)
            log(Loc.S.LogPs3OverlayAdded(Additions.Count), LogLevel.Info);
    }
}