namespace Common.Models;

public sealed record IsoEntry(string Path, long Size, IReadOnlyList<IsoExtent> Extents, DateTime Modified = default);