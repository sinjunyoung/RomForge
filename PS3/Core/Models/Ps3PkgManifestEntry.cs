namespace PS3.Core.Models;

public sealed record Ps3PkgManifestEntry(string Name, string Path, uint Flags)
{
    private const byte DirectoryType = 4;

    public bool IsDirectory => (Flags & 0xFF) == DirectoryType;
}