using RomForge.Core.Services.Browser;
using System.Collections.ObjectModel;

namespace RomForge.Core.ViewModels.Browser;

public sealed class BrowserTreeController(Action<string> onFolderSelected)
{
    private readonly Dictionary<string, BrowserTreeNode> _nodes = new(StringComparer.OrdinalIgnoreCase);
    private bool _syncing;

    public ObservableCollection<BrowserTreeNode> Roots { get; } = [];

    public bool Contains(string folder) => _nodes.ContainsKey(folder);

    public void Build(BrowserFileIndex index, string? rootName)
    {
        Clear();

        var root = new BrowserTreeNode(rootName, string.Empty, OnSelected) { IsExpanded = true };

        _nodes[string.Empty] = root;

        foreach (var folder in index.EnumerateFolders())
        {
            var node = new BrowserTreeNode(folder.Name, folder.Path, OnSelected);

            _nodes[folder.Path] = node;

            _nodes[folder.ParentPath].Children.Add(node);
        }

        Roots.Add(root);
    }

    public void Clear()
    {
        Roots.Clear();
        _nodes.Clear();
    }

    public void Sync(string folder)
    {
        if (!_nodes.TryGetValue(folder, out var node))
            return;

        _syncing = true;

        try
        {
            string path = string.Empty;

            foreach (string part in folder.Split('/', StringSplitOptions.RemoveEmptyEntries))
            {
                if (_nodes.TryGetValue(path, out var ancestor))
                    ancestor.IsExpanded = true;

                path = path.Length == 0 ? part : path + "/" + part;
            }

            node.IsSelected = true;
        }
        finally
        {
            _syncing = false;
        }
    }

    private void OnSelected(BrowserTreeNode node)
    {
        if (!_syncing)
            onFolderSelected(node.FullPath);
    }
}
