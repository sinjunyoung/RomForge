namespace PS3.Core.Models;

public sealed record Ps3PkgBuildItem(string Name, string Path, uint Flags, long Size, Func<Stream>? Open)
{
    private const byte DirectoryType = 4;

    public bool IsDirectory => (Flags & 0xFF) == DirectoryType;
}