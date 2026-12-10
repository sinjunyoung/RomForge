using Common.Services;
using RomForge.Core.Models.PS3;
using RomForge.Core.Models.PSVita;
using System.Windows.Media;

namespace RomForge.Core.ViewModels.PS3;

public class Ps3RowViewModel(Ps3CatalogItem item, Ps3CatalogGroup? group, bool isChild, Func<Ps3CatalogItem, bool> isChecked, Action<Ps3CatalogItem, bool> setChecked) : ViewModelBase
{
    public Ps3CatalogItem Item { get; } = item;

    public Ps3CatalogGroup? Group { get; } = group;

    public bool IsChild { get; } = isChild;

    public bool HasChildren => !IsChild && Group?.HasChildren == true;

    public bool IsExpanded { get; set { if (SetProperty(ref field, value)) OnPropertyChanged(nameof(ExpandGlyph)); } }

    public string ExpandGlyph => !HasChildren ? string.Empty : IsExpanded ? "▼" : "▶";

    public bool IsChecked { get => isChecked(Item); set { setChecked(Item, value); OnPropertyChanged(); } }

    public string Category => Item.Kind switch
    {
        NpsEntryKind.Game => "Game",
        NpsEntryKind.Update => "Update",
        _ => "DLC",
    };

    public SolidColorBrush CategoryBadgeColor => Item.Kind switch
    {
        NpsEntryKind.Game => new SolidColorBrush(Color.FromRgb(0x3B, 0x82, 0xF6)),
        NpsEntryKind.Update => new SolidColorBrush(Color.FromRgb(0x10, 0xB9, 0x81)),
        _ => new SolidColorBrush(Color.FromRgb(0x8B, 0x5C, 0xF6)),
    };

    public string TitleId => Item.TitleId;

    public string ChildSummary => IsChild || Group is null ? string.Empty : CatalogChildSummary.Format(Group.Updates.Count, Group.Dlcs.Count);

    public bool HasChildSummary => ChildSummary.Length > 0;

    public string Region => Item.Region;

    public string Name => Item.Name;

    public string KoreanName => Item.KoreanName;

    public bool HasKoreanName => !string.IsNullOrEmpty(Item.KoreanName);

    public string Size => Item.Size > 0 ? FileSize.FormatSize(Item.Size) : string.Empty;

    public void RefreshChecked() => OnPropertyChanged(nameof(IsChecked));

    public void RefreshChildren()
    {
        OnPropertyChanged(nameof(HasChildren));
        OnPropertyChanged(nameof(ExpandGlyph));
        OnPropertyChanged(nameof(ChildSummary));
        OnPropertyChanged(nameof(HasChildSummary));
    }
}