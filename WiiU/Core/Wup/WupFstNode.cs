using WiiU.Core.Models;

namespace WiiU.Core.Wup;

internal sealed class WupFstNode(string name, WupFileEntry? file, string rulePath)
{
    private const byte TypeDirectory = 0x01;
    private const byte TypeWiiVirtualConsole = 0x02;

    public string Name { get; } = name;

    public WupFileEntry? File { get; } = file;

    public string RulePath { get; } = rulePath;

    public bool IsDirectory => File is null;

    public long Length => File?.Length ?? 0;

    public WupFstNode? Parent { get; private set; }

    public List<WupFstNode> Children { get; } = [];

    public WupPackContent? Content { get; set; }

    public int EntryIndex { get; set; }

    public int NameOffset { get; set; }

    public int NextIndex { get; set; }

    public long DataOffset { get; set; }

    public byte EntryType
    {
        get
        {
            byte type = IsDirectory ? TypeDirectory : (byte)0;

            if (Name.EndsWith("nfs", StringComparison.Ordinal))
                type |= TypeWiiVirtualConsole;

            return type;
        }
    }

    public void Add(WupFstNode child)
    {
        child.Parent = this;
        Children.Add(child);
    }
}