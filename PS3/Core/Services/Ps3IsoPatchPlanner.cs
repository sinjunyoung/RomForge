using Patch.Core;
using Patch.Core.Enums;
using Patch.Core.Models;
using Patch.Core.Services;
using PS3.Core.Models;

namespace PS3.Core.Services;

public static class Ps3IsoPatchPlanner
{
    public static readonly string[] Anchors = [Ps3IsoBuilder.GameFolderName, "USRDIR"];

    private static readonly string[] LooseExtensions = [".xdelta", ".xdelta3", ".vcdiff", ".ups", ".bps"];

    public static Ps3IsoPatchTargets Build(PatchFileIndex index, Ps3IsoNode root)
    {
        bool keepGameFolder = HasGameFolder(index);
        var targets = new Dictionary<string, Ps3IsoNode>(StringComparer.OrdinalIgnoreCase);

        foreach (var file in EnumerateFiles(root))
            targets.TryAdd(KeyOf(file.RelativePath, keepGameFolder), file);

        var overwrites = new Dictionary<string, PatchFileRef>(StringComparer.OrdinalIgnoreCase);
        var patches = new Dictionary<string, List<PlannedPatch>>(StringComparer.OrdinalIgnoreCase);
        var additions = new Dictionary<string, PatchFileRef>(StringComparer.OrdinalIgnoreCase);
        var byName = new Dictionary<string, List<PatchFileRef>>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in index.Entries)
        {
            string key = KeyOf(PathOf(entry), keepGameFolder);

            if (entry.Kind == PatchFileKind.Overwrite)
            {
                if (targets.ContainsKey(key))
                    overwrites[key] = entry.File;
                else if (IsGamePath(entry))
                    additions[AdditionPath(key)] = entry.File;

                continue;
            }

            if (targets.ContainsKey(key))
            {
                if (!patches.TryGetValue(key, out var list))
                    patches[key] = list = [];

                list.Add(new PlannedPatch(entry.File, false));
                continue;
            }

            if (!byName.TryGetValue(entry.BaseName, out var named))
                byName[entry.BaseName] = named = [];

            named.Add(entry.File);
        }

        int exact = patches.Count;

        foreach (var (key, node) in targets)
        {
            if (overwrites.ContainsKey(key) || patches.ContainsKey(key) || !byName.TryGetValue(node.Name, out var named))
                continue;

            var candidates = named.Where(AllowsLooseMatch).Select(f => new PlannedPatch(f, false)).ToList();

            if (candidates.Count > 0)
                patches[key] = candidates;
        }

        return new Ps3IsoPatchTargets(overwrites, patches.ToDictionary(p => p.Key, p => (IReadOnlyList<PlannedPatch>)p.Value, StringComparer.OrdinalIgnoreCase), additions, exact, patches.Count - exact, targets);
    }

    public static IEnumerable<Ps3IsoNode> EnumerateFiles(Ps3IsoNode directory)
    {
        foreach (var child in directory.Children)
        {
            if (child.IsDirectory)
            {
                foreach (var nested in EnumerateFiles(child))
                    yield return nested;
            }
            else
            {
                yield return child;
            }
        }
    }

    private static bool HasGameFolder(PatchFileIndex index) => index.Entries.Any(e => Segments(e).FirstOrDefault()?.Equals(Ps3IsoBuilder.GameFolderName, StringComparison.OrdinalIgnoreCase) == true);

    private static string[] Segments(PatchFileEntry entry)
    {
        var segments = entry.RelativeDir.Replace(Path.DirectorySeparatorChar, '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        int anchor = Array.FindIndex(segments, s => Anchors.Contains(s, StringComparer.OrdinalIgnoreCase));

        return anchor > 0 ? segments[anchor..] : segments;
    }

    private static bool IsGamePath(PatchFileEntry entry) => Segments(entry).FirstOrDefault() is { } first && Anchors.Contains(first, StringComparer.OrdinalIgnoreCase);

    private static string AdditionPath(string key)
    {
        string prefix = Ps3IsoBuilder.GameFolderName + "/";
        return key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? key : prefix + key;
    }

    private static string PathOf(PatchFileEntry entry)
    {
        var segments = Segments(entry);

        return segments.Length == 0 ? entry.BaseName : string.Join('/', segments) + "/" + entry.BaseName;
    }

    private static bool AllowsLooseMatch(PatchFileRef file)
    {
        string extension = Path.GetExtension(file.DisplayName);

        if (PatchFileIndex.PatchExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
            return LooseExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase);

        byte[] header = new byte[8];

        using var stream = file.OpenRead();

        int read = stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);

        return PatchMatchPolicy.AllowsLooseNameMatch(UniversalPatcher.DetectFormat(header.AsSpan(0, read)));
    }

    private static string KeyOf(string path, bool keepGameFolder)
    {
        string prefix = Ps3IsoBuilder.GameFolderName + "/";
        return !keepGameFolder && path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? path[prefix.Length..] : path;
    }
}