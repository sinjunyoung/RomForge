namespace PS3.Core.Models;

public sealed record Ps3IsoEntry(string Path, long Size, IReadOnlyList<Ps3IsoExtent> Extents);