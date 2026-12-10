using RomForge.Core.Models.PS3;
using RomForge.Core.Models.PSVita;
using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Xml;
using System.Xml.Linq;

namespace RomForge.Core.Services.PS3;

public static class Ps3UpdateService
{
    private const string UrlFormat = "https://a0.ww.np.dl.playstation.net/tpl/np/{0}/{0}-ver.xml";
    private const string PackageElement = "package";
    private const string TitleElement = "TITLE";

    private static readonly HttpClient Client = Ps3NpCertificate.CreateClient(TimeSpan.FromSeconds(20));
    private static readonly ConcurrentDictionary<string, string> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static bool IsTitleId(string? text) => text is { Length: 9 } && text.Take(4).All(char.IsAsciiLetter) && text.Skip(4).All(char.IsAsciiDigit);

    public static Task<IReadOnlyList<Ps3CatalogItem>> GetUpdatesAsync(Ps3CatalogItem game, CancellationToken ct) => GetUpdatesAsync(game.TitleId, game.Region, game.Name, ct);

    public static async Task<IReadOnlyList<Ps3CatalogItem>> GetUpdatesAsync(string titleId, string region, string? name, CancellationToken ct)
    {
        titleId = titleId.ToUpperInvariant();

        if (!Cache.TryGetValue(titleId, out string? xml))
        {
            using var response = await Client.GetAsync(string.Format(CultureInfo.InvariantCulture, UrlFormat, titleId), ct);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                xml = string.Empty;
            }
            else
            {
                response.EnsureSuccessStatusCode();
                xml = await response.Content.ReadAsStringAsync(ct);
            }

            Cache[titleId] = xml;
        }

        return Parse(xml, titleId, region, name);
    }

    public static string GetRegion(string titleId) => titleId.Length < 3 ? string.Empty : char.ToUpperInvariant(titleId[2]) switch
    {
        'J' => "JP",
        'U' => "US",
        'E' => "EU",
        'A' or 'H' or 'K' => "ASIA",
        _ => string.Empty,
    };

    private static List<Ps3CatalogItem> Parse(string xml, string titleId, string region, string? name)
    {
        if (string.IsNullOrWhiteSpace(xml))
            return [];

        XDocument document;

        try
        {
            document = XDocument.Parse(xml);
        }
        catch (XmlException)
        {
            return [];
        }

        if (string.IsNullOrWhiteSpace(name))
            name = document.Descendants(TitleElement).Select(e => e.Value.Trim()).LastOrDefault(v => v.Length > 0) ?? titleId;

        var items = new List<Ps3CatalogItem>();

        foreach (var package in document.Descendants(PackageElement))
        {
            string url = (string?)package.Attribute("url") ?? string.Empty;
            string version = (string?)package.Attribute("version") ?? string.Empty;

            if (url.Length == 0 || version.Length == 0)
                continue;

            _ = long.TryParse((string?)package.Attribute("size"), NumberStyles.Integer, CultureInfo.InvariantCulture, out long size);

            items.Add(new Ps3CatalogItem
            {
                Kind = NpsEntryKind.Update,
                TitleId = titleId,
                Region = region,
                Name = $"{name} v{version}",
                Url = url,
                Size = size,
                Sha1 = (string?)package.Attribute("sha1sum") ?? string.Empty,
                Version = version
            });
        }

        return [.. items.OrderBy(i => i.Version, StringComparer.OrdinalIgnoreCase)];
    }
}