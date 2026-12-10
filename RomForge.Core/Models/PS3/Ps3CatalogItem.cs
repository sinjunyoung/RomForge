using RomForge.Core.Models.PSVita;

namespace RomForge.Core.Models.PS3;

public sealed class Ps3CatalogItem
{
    public NpsEntryKind Kind { get; init; }

    public string TitleId { get; init; } = string.Empty;

    public string Region { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string Url { get; init; } = string.Empty;

    public string? Rap { get; init; }

    public string ContentId { get; init; } = string.Empty;

    public long Size { get; init; }

    public string Sha256 { get; init; } = string.Empty;

    public string Sha1 { get; init; } = string.Empty;

    public string Version { get; init; } = string.Empty;

    public IReadOnlyList<string> KoreanNames { get; set; } = [];

    public string KoreanName => KoreanNames.Count > 0 ? KoreanNames[0] : string.Empty;

    public bool HasRap => !string.IsNullOrEmpty(Rap);
}