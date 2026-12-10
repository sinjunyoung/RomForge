using System.Text;

namespace WiiU.Core.Wup;

internal sealed class WupFstLayout
{
    private const int FileAlignment = 0x20;

    private readonly List<WupFstNode> _entries = [];
    private readonly MemoryStream _names = new();

    private WupFstLayout() { }

    public IReadOnlyList<WupFstNode> Entries => _entries;

    public byte[] NameTable { get; private set; } = [];

    public static WupFstLayout Build(WupFstNode root, IReadOnlyList<WupPackContent> contents)
    {
        foreach (var content in contents)
        {
            content.Files.Clear();
            content.DataSize = 0;
        }

        var layout = new WupFstLayout();

        layout.Visit(root);
        layout.NameTable = layout._names.ToArray();

        return layout;
    }

    private void Visit(WupFstNode node)
    {
        node.EntryIndex = _entries.Count;
        node.NameOffset = (int)_names.Length;

        _names.Write(Encoding.UTF8.GetBytes(node.Name));
        _names.WriteByte(0);
        _entries.Add(node);

        if (!node.IsDirectory)
        {
            WupPackContent content = node.Content!;

            node.DataOffset = content.DataSize;
            content.DataSize += AlignUp(node.Length, FileAlignment);
            content.Files.Add(node);

            return;
        }

        foreach (var child in node.Children)
            Visit(child);

        node.NextIndex = _entries.Count;
    }

    private static long AlignUp(long value, int alignment) => (value + alignment - 1) / alignment * alignment;
}