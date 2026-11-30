using System.Collections.ObjectModel;

namespace RomForge.Core.ViewModels.Browser;

public sealed class BrowserTreeNode(string? name, string fullPath, Action<BrowserTreeNode> onSelected) : ViewModelBase
{
    public string? Name { get; } = name;

    public string FullPath { get; } = fullPath;

    public bool IsRoot => FullPath.Length == 0;

    public ObservableCollection<BrowserTreeNode> Children { get; } = [];

    public bool IsExpanded { get; set { SetProperty(ref field, value); } }

    public bool IsSelected
    {
        get;
        set
        {
            if (SetProperty(ref field, value) && value)
                onSelected(this);
        }
    }
}
