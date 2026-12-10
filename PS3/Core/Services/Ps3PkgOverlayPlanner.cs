using PS3.Core.Models;

namespace PS3.Core.Services;

public static class Ps3PkgOverlayPlanner
{
    private const string TitleIdKey = "TITLE_ID";
    private const string VersionKey = "VERSION";
    private const string AppVersionKey = "APP_VER";
    private const string HddRoot = "dev_hdd0";
    private const string HddGame = "game";
    private const int HddPrefixParts = 3;

    private static readonly string[] VersionKeys = [AppVersionKey, VersionKey];

    public static Ps3PkgOverlayPlan Plan(Ps3PkgReader pkg, Ps3IsoNode root, IPs3IsoSource source, CancellationToken ct)
    {
        var files = new Dictionary<string, Ps3IsoNode>(StringComparer.OrdinalIgnoreCase);

        foreach (var file in Ps3IsoPatchPlanner.EnumerateFiles(root))
            files.TryAdd(file.RelativePath, file);

        var items = new List<Ps3PkgOverlayItem>();
        Ps3PkgEntry? sfoEntry = null;

        foreach (var entry in pkg.Entries)
        {
            ct.ThrowIfCancellationRequested();

            if (entry.IsDirectory)
                continue;

            string path = TargetPath(entry.Path);

            if (path.Equals(Ps3IsoBuilder.ParamSfoName, StringComparison.OrdinalIgnoreCase))
            {
                sfoEntry = entry;
                continue;
            }

            string key = Ps3IsoBuilder.GameFolderName + "/" + path;

            files.TryGetValue(key, out var target);
            items.Add(new Ps3PkgOverlayItem(entry, key, target));
        }

        if (sfoEntry is null || !files.TryGetValue(Ps3IsoBuilder.GameFolderName + "/" + Ps3IsoBuilder.ParamSfoName, out var isoSfoNode))
            return new Ps3PkgOverlayPlan(items, null, null, null, null, null, null);

        using var memory = new MemoryStream();

        pkg.CopyTo(sfoEntry, memory, null);

        byte[] pkgSfo = memory.ToArray();
        byte[] isoSfo = Ps3IsoNodeContent.ReadAll(isoSfoNode, source, ct);
        byte[]? updated = Ps3Sfo.CopyStrings(isoSfo, pkgSfo, VersionKeys);

        return new Ps3PkgOverlayPlan(items, isoSfoNode, updated, Ps3Sfo.ReadString(pkgSfo, TitleIdKey), Ps3Sfo.ReadString(isoSfo, TitleIdKey), ReadVersion(isoSfo), ReadVersion(updated ?? isoSfo));
    }

    private static string? ReadVersion(byte[] sfo) => Ps3Sfo.ReadString(sfo, VersionKey) ?? Ps3Sfo.ReadString(sfo, AppVersionKey);

    private static string TargetPath(string path)
    {
        var parts = path.Split('/');
        return parts.Length > HddPrefixParts && parts[0].Equals(HddRoot, StringComparison.OrdinalIgnoreCase) && parts[1].Equals(HddGame, StringComparison.OrdinalIgnoreCase) ? string.Join('/', parts[HddPrefixParts..]) : path;
    }
}