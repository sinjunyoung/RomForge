namespace RomForge.Core.ViewModels;

public static class CatalogChildSummary
{
    public static string Format(int updates, int dlcs)
    {
        var parts = new List<string>(2);

        if (updates > 0)
            parts.Add($"{updates} UPD");

        if (dlcs > 0)
            parts.Add($"{dlcs} DLC");

        return string.Join(", ", parts);
    }
}