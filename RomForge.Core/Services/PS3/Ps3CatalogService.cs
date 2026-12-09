using Common.Localization;
using RomForge.Core.Models.PS3;
using RomForge.Core.Models.PSVita;
using RomForge.Core.Services.PSVita;
using System.IO;

namespace RomForge.Core.Services.PS3;

public sealed class Ps3CatalogService
{
    private const string GamesFileName = "PS3_GAMES.tsv";
    private const string DlcsFileName = "PS3_DLCS.tsv";
    private const string KoreanNamesFileName = "PS3_NAMES_KO.tsv";
    private const int RapHexLength = 32;

    private static readonly Lazy<Ps3CatalogService> _instance = new(() => new Ps3CatalogService());

    public static Ps3CatalogService Instance => _instance.Value;

    private readonly Lock _loadLock = new();
    private List<Ps3CatalogGroup> _groups = [];
    private Task? _loadTask;

    public IReadOnlyList<string> Regions { get; private set; } = [];

    public bool IsLoaded { get; private set; }

    public static bool RequiredFilesExist
    {
        get
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;

            return File.Exists(Path.Combine(baseDir, GamesFileName)) || File.Exists(Path.Combine(baseDir, DlcsFileName));
        }
    }

    private Ps3CatalogService() { }

    public Task LoadAsync()
    {
        if (IsLoaded)
            return Task.CompletedTask;

        lock (_loadLock)
        {
            if (_loadTask is { IsFaulted: false })
                return _loadTask;

            return _loadTask = Task.Run(Load);
        }
    }

    public List<Ps3CatalogGroup> Search(string? titleId, string? region, string? name)
    {
        IEnumerable<Ps3CatalogGroup> query = _groups;

        if (!string.IsNullOrWhiteSpace(titleId))
        {
            string keyword = titleId.Trim();

            query = query.Where(g => g.Item.TitleId.Contains(keyword, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(region))
            query = query.Where(g => string.Equals(g.Item.Region, region, StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrWhiteSpace(name))
        {
            string keyword = name.Trim();
            string compactKeyword = NpsCatalogText.Compact(keyword);

            query = query.Where(g => MatchesName(g.Item, keyword, compactKeyword) || g.Dlcs.Any(d => NpsCatalogText.Contains(d.Name, keyword, compactKeyword)));
        }

        return [.. query];
    }

    private void Load()
    {
        string baseDir = AppDomain.CurrentDomain.BaseDirectory;
        string gamesPath = Path.Combine(baseDir, GamesFileName);
        string dlcsPath = Path.Combine(baseDir, DlcsFileName);

        if (!File.Exists(gamesPath) && !File.Exists(dlcsPath))
            throw new FileNotFoundException(Loc.S.ErrNpsTsvNotFound(GamesFileName), gamesPath);

        var groups = new List<Ps3CatalogGroup>();
        var primary = new Dictionary<string, Ps3CatalogGroup>(StringComparer.OrdinalIgnoreCase);
        var seenUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (File.Exists(gamesPath))
        {
            foreach (var row in NpsTsvReader.Read(gamesPath, "Title ID", "PKG direct link"))
            {
                var item = CreateItem(row, NpsEntryKind.Game);

                if (item is null || !seenUrls.Add(item.Url))
                    continue;

                var group = new Ps3CatalogGroup(item);

                groups.Add(group);
                primary.TryAdd(item.TitleId, group);
            }
        }

        if (File.Exists(dlcsPath))
        {
            foreach (var row in NpsTsvReader.Read(dlcsPath, "Title ID", "PKG direct link"))
            {
                var item = CreateItem(row, NpsEntryKind.Dlc);

                if (item is null || !seenUrls.Add(item.Url))
                    continue;

                if (primary.TryGetValue(item.TitleId, out var parent))
                    parent.Dlcs.Add(item);
                else
                    groups.Add(new Ps3CatalogGroup(item));
            }
        }

        string koreanNamesPath = Path.Combine(baseDir, KoreanNamesFileName);

        if (File.Exists(koreanNamesPath))
            AttachKoreanNames(koreanNamesPath, groups);

        foreach (var group in groups)
            group.Dlcs.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));

        _groups = [.. groups.OrderBy(g => g.Item.Name, StringComparer.OrdinalIgnoreCase).ThenBy(g => g.Item.TitleId, StringComparer.OrdinalIgnoreCase)];
        Regions = [.. _groups.Select(g => g.Item.Region).Where(r => !string.IsNullOrWhiteSpace(r)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(r => r, StringComparer.OrdinalIgnoreCase)];
        IsLoaded = true;
    }

    private static void AttachKoreanNames(string path, List<Ps3CatalogGroup> groups)
    {
        var names = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in NpsTsvReader.Read(path, "Title ID", "Korean Name"))
            names[row["Title ID"]] = [.. row["Korean Name"].Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

        foreach (var group in groups)
        {
            if (group.Item.Kind == NpsEntryKind.Game && names.TryGetValue(group.Item.TitleId, out var koreanNames))
                group.Item.KoreanNames = koreanNames;
        }
    }

    private static bool MatchesName(Ps3CatalogItem item, string keyword, string compactKeyword)
    {
        if (NpsCatalogText.Contains(item.Name, keyword, compactKeyword))
            return true;

        foreach (string koreanName in item.KoreanNames)
        {
            if (NpsCatalogText.Contains(koreanName, keyword, compactKeyword))
                return true;
        }

        return false;
    }

    private static Ps3CatalogItem? CreateItem(NpsTsvRow row, NpsEntryKind kind)
    {
        string titleId = row["Title ID"];
        string url = row["PKG direct link"];

        if (string.IsNullOrEmpty(titleId) || !NpsCatalogText.IsDownloadableUrl(url))
            return null;

        string rap = row["RAP"];
        bool hasRap = rap.Length == RapHexLength && rap.All(Uri.IsHexDigit);

        _ = long.TryParse(row["File Size"], out long size);

        return new Ps3CatalogItem
        {
            Kind = kind,
            TitleId = titleId,
            Region = row["Region"],
            Name = row["Name"],
            Url = url,
            Rap = hasRap ? rap : null,
            ContentId = row["Content ID"],
            Size = size,
            Sha256 = row["SHA256"]
        };
    }
}
