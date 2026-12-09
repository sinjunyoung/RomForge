namespace RomForge.Core.Models.PS3;

public sealed class Ps3CatalogGroup(Ps3CatalogItem item)
{
    public Ps3CatalogItem Item { get; } = item;

    public List<Ps3CatalogItem> Dlcs { get; } = [];

    public bool HasChildren => Dlcs.Count > 0;
}
