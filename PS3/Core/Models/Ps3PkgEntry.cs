namespace PS3.Core.Models;

public sealed record Ps3PkgEntry(string Path, string RawName, long DataOffset, long Size, uint Flags)
{
    private const byte FolderType = 4;
    private const uint PspKeyFlag = 0x10000000;

    public byte Type => (byte)(Flags & 0xFF);

    public bool IsDirectory => Type == FolderType;

    public bool UsesPspKey => (Flags & PspKeyFlag) != 0;
}