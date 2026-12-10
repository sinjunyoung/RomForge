using PS3.Core.Models;

namespace PS3.Core.Services;

public static class Ps3PkgItemMerger
{
    public static IReadOnlyList<Ps3PkgBuildItem> Merge(IReadOnlyList<Ps3PkgBuildItem> baseItems, IReadOnlyList<Ps3PkgBuildItem> updateItems, out int replaced)
    {
        var result = baseItems.ToList();
        var index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        string prefix = Ps3PkgItemSource.FindPrefix(result);

        replaced = 0;

        for (int i = 0; i < result.Count; i++)
            index.TryAdd(result[i].Path, i);

        foreach (var update in updateItems)
        {
            if (index.TryGetValue(update.Path, out int i))
            {
                if (update.IsDirectory || result[i].IsDirectory)
                    continue;

                result[i] = result[i] with { Flags = update.Flags, Size = update.Size, Open = update.Open };
                replaced++;
                continue;
            }

            index[update.Path] = result.Count;
            result.Add(update with { Name = prefix + update.Path });
        }

        return result;
    }
}