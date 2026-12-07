using Common.Models;
using RomForge.Core.Models.Browser;

namespace RomForge.Core.Services.Browser;

public sealed class BrowserFileIndex(IReadOnlyList<BrowserFile> files)
{
    public IReadOnlyList<BrowserFile> Files { get; } = files;

    public IEnumerable<BrowserFolder> EnumerateFolders()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var file in Files)
        {
            string[] parts = file.Path.Split('/');
            string parent = string.Empty;

            for (int i = 0; i < parts.Length - 1; i++)
            {
                string path = parent.Length == 0 ? parts[i] : parent + "/" + parts[i];

                if (seen.Add(path))
                    yield return new BrowserFolder(parts[i], path, parent);

                parent = path;
            }
        }
    }

    public IEnumerable<BrowserFile> FilesUnder(string folder)
    {
        string prefix = folder + "/";

        return Files.Where(f => f.Path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
    }

    public List<BrowserListEntry> List(string currentFolder, string keyword)
    {
        string prefix = currentFolder.Length == 0 ? string.Empty : currentFolder + "/";

        return keyword.Length > 0 ? Search(currentFolder, prefix, keyword) : Browse(prefix);
    }

    private List<BrowserListEntry> Browse(string prefix)
    {
        var folders = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var files = new List<BrowserFile>();

        foreach (var file in Files)
        {
            if (!file.Path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                continue;

            string rest = file.Path[prefix.Length..];
            int slash = rest.IndexOf('/');

            if (slash >= 0)
                folders.Add(rest[..slash]);
            else
                files.Add(file);
        }

        List<BrowserListEntry> result = [.. folders.Select(name => new BrowserListEntry(name, prefix + name, null))];

        result.AddRange(files.Select(f => new BrowserListEntry(f.Path[(f.Path.LastIndexOf('/') + 1)..], f.Path, f)));

        return result;
    }

    private List<BrowserListEntry> Search(string currentFolder, string prefix, string keyword)
    {
        var folders = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var files = new List<BrowserFile>();

        foreach (var file in Files)
        {
            if (!file.Path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                continue;

            string[] parts = file.Path[prefix.Length..].Split('/');
            string folderPath = currentFolder;

            for (int i = 0; i < parts.Length - 1; i++)
            {
                folderPath = folderPath.Length == 0 ? parts[i] : folderPath + "/" + parts[i];

                if (parts[i].Contains(keyword, StringComparison.OrdinalIgnoreCase))
                    folders.Add(folderPath);
            }

            if (parts[^1].Contains(keyword, StringComparison.OrdinalIgnoreCase))
                files.Add(file);
        }

        List<BrowserListEntry> result = [.. folders.Select(folder => new BrowserListEntry(folder[prefix.Length..], folder, null))];

        result.AddRange(files.Select(f => new BrowserListEntry(f.Path[prefix.Length..], f.Path, f)));

        return result;
    }
}