namespace RomForge.Core.Models.PS3;

public sealed class Ps3CatalogGroup(Ps3CatalogItem item)
{
    public Ps3CatalogItem Item { get; } = item;

    public List<Ps3CatalogItem> Updates { get; } = [];

    public List<Ps3CatalogItem> Dlcs { get; } = [];

    public bool HasChildren => Updates.Count > 0 || Dlcs.Count > 0;
}