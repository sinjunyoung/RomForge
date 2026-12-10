using Common.Models;

namespace PS3.Core.Models;

public sealed class Ps3IsoNode(string name, string sourcePath, bool isDirectory, long size, DateTime modified, Ps3IsoNode? parent)
{
    public string Name { get; } = name;

    public string SourcePath { get; } = sourcePath;

    public bool IsDirectory { get; } = isDirectory;

    public long Size { get; private set; } = size;

    public DateTime Modified { get; } = modified;

    public Ps3IsoNode? Parent { get; } = parent;

    public List<Ps3IsoNode> Children { get; } = [];

    public IsoEntry? SourceEntry { get; init; }

    public Func<Stream>? OpenReplacement { get; private set; }

    public string RelativePath => Parent is null || Parent.Parent is null ? Name : Parent.RelativePath + "/" + Name;

    public byte[] PrimaryId { get; set; } = [];

    public byte[] JolietId { get; set; } = [];

    public int PrimaryNumber { get; set; }

    public int JolietNumber { get; set; }

    public long PrimaryLba { get; set; }

    public long JolietLba { get; set; }

    public int PrimarySectors { get; set; }

    public int JolietSectors { get; set; }

    public List<Ps3IsoPart> Parts { get; } = [];

    public void Replace(Func<Stream> open, long length)
    {
        OpenReplacement = open;
        Size = length;
    }

    public byte[] IdOf(bool joliet) => joliet ? JolietId : PrimaryId;

    public long LbaOf(bool joliet) => joliet ? JolietLba : PrimaryLba;

    public int SectorsOf(bool joliet) => joliet ? JolietSectors : PrimarySectors;

    public int NumberOf(bool joliet) => joliet ? JolietNumber : PrimaryNumber;
}