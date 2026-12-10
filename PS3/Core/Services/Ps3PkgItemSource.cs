using PS3.Core.IO;
using PS3.Core.Models;

namespace PS3.Core.Services;

public static class Ps3PkgItemSource
{
    private const uint NewFileFlags = 0x80000003;
    private const uint NewDirectoryFlags = 0x80000004;

    public static IReadOnlyList<Ps3PkgBuildItem> FromReader(Ps3PkgReader reader) =>
        [.. reader.Entries.Select(e => e.IsDirectory ? new Ps3PkgBuildItem(e.RawName, e.Path, e.Flags, 0, null) : new Ps3PkgBuildItem(e.RawName, e.Path, e.Flags, e.Size, () => new Ps3PkgEntryStream(reader, e)))];

    public static IReadOnlyList<Ps3PkgBuildItem> FromFolder(string folder, Ps3PkgManifest manifest, CancellationToken ct)
    {
        var items = new List<Ps3PkgBuildItem>();
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in manifest.Entries)
        {
            ct.ThrowIfCancellationRequested();

            known.Add(entry.Path);

            if (entry.IsDirectory)
            {
                items.Add(new Ps3PkgBuildItem(entry.Name, entry.Path, entry.Flags, 0, null));
                continue;
            }

            string full = Path.Combine(folder, entry.Path.Replace('/', Path.DirectorySeparatorChar));

            if (File.Exists(full))
                items.Add(FileItem(entry.Name, entry.Path, entry.Flags, full));
        }

        string prefix = FindPrefix(items);

        foreach (string full in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.OrdinalIgnoreCase))
        {
            ct.ThrowIfCancellationRequested();

            string relative = Path.GetRelativePath(folder, full).Replace(Path.DirectorySeparatorChar, '/');

            if (!known.Add(relative))
                continue;

            AddMissingDirectories(relative, prefix, known, items);
            items.Add(FileItem(prefix + relative, relative, NewFileFlags, full));
        }

        return items;
    }

    public static long CountBytes(IReadOnlyList<Ps3PkgBuildItem> items) => items.Sum(i => i.Size);

    public static string FindPrefix(IEnumerable<Ps3PkgBuildItem> items)
    {
        foreach (var item in items)
        {
            string name = item.Name.Replace('\\', '/');

            if (item.Path.Length > 0 && name.EndsWith(item.Path, StringComparison.Ordinal))
                return item.Name[..^item.Path.Length];
        }

        return string.Empty;
    }

    public static void AddMissingDirectories(string relative, string prefix, HashSet<string> known, List<Ps3PkgBuildItem> items)
    {
        int slash = relative.IndexOf('/');

        while (slash > 0)
        {
            string directory = relative[..slash];

            if (known.Add(directory))
                items.Add(new Ps3PkgBuildItem(prefix + directory, directory, NewDirectoryFlags, 0, null));

            slash = relative.IndexOf('/', slash + 1);
        }
    }

    private static Ps3PkgBuildItem FileItem(string name, string path, uint flags, string fullPath) => new(name, path, flags, new FileInfo(fullPath).Length, () => new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.SequentialScan));
}