namespace WiiU.Core.Wup;

internal sealed class WupPackContent(ushort index, bool isHashed, ushort groupId, ulong ownerTitleId, ushort entryFlags, bool isFst)
{
    private const ushort TypeEncrypted = 0x0001;
    private const ushort TypeHashed = 0x0002;
    private const ushort TypeContent = 0x2000;

    public ushort Index { get; } = index;

    public uint Id => Index;

    public bool IsHashed { get; } = isHashed;

    public ushort GroupId { get; } = groupId;

    public ulong OwnerTitleId { get; } = ownerTitleId;

    public ushort EntryFlags { get; } = entryFlags;

    public bool IsFst { get; } = isFst;

    public ushort Type => (ushort)(TypeContent | TypeEncrypted | (IsHashed ? TypeHashed : 0));

    public List<WupFstNode> Files { get; } = [];

    public long DataSize { get; set; }

    public ulong StoredSize { get; set; }

    public byte[] Hash { get; set; } = new byte[20];

    public string AppFileName => $"{Id:x8}.app";

    public string H3FileName => $"{Id:x8}.h3";

    public static WupPackContent CreateFst() => new(0, false, 0, 0, 0, true);
}