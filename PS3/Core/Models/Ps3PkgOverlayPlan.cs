namespace PS3.Core.Models;

public sealed record Ps3PkgOverlayPlan(IReadOnlyList<Ps3PkgOverlayItem> Items, Ps3IsoNode? IsoSfoNode, byte[]? UpdatedSfo, string? PkgTitleId, string? IsoTitleId, string? OldVersion, string? NewVersion)
{
    public int ReplacedCount => Items.Count(i => i.Target is not null);

    public int AddedCount => Items.Count - ReplacedCount;

    public bool TitleMismatch => !string.IsNullOrEmpty(PkgTitleId) && !string.IsNullOrEmpty(IsoTitleId) && !Normalize(PkgTitleId).Equals(Normalize(IsoTitleId), StringComparison.OrdinalIgnoreCase);

    private static string Normalize(string titleId) => titleId.Replace("-", string.Empty);
}