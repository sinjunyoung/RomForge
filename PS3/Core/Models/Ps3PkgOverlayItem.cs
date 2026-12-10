namespace PS3.Core.Models;

public sealed record Ps3PkgOverlayItem(Ps3PkgEntry Entry, string TargetPath, Ps3IsoNode? Target);