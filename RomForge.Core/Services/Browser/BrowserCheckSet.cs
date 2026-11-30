using Common.Models;

namespace RomForge.Core.Services.Browser;

public sealed class BrowserCheckSet
{
    private readonly HashSet<string> _paths = new(StringComparer.OrdinalIgnoreCase);

    public int ExplicitCount => _paths.Count;

    public string? SingleExplicitPath => _paths.Count == 1 ? _paths.First() : null;

    public void Set(string path, bool isDirectory, bool value)
    {
        if (!value)
        {
            _paths.Remove(path);

            return;
        }

        if (isDirectory)
        {
            string prefix = path + "/";

            _paths.RemoveWhere(p => p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        }

        _paths.Add(path);
    }

    public void Clear() => _paths.Clear();

    public bool IsChecked(string path) => _paths.Contains(path) || IsAncestorChecked(path);

    public bool IsAncestorChecked(string path)
    {
        int slash;

        while ((slash = path.LastIndexOf('/')) > 0)
        {
            path = path[..slash];

            if (_paths.Contains(path))
                return true;
        }

        return false;
    }

    public int CountFiles(IEnumerable<BrowserFile> files) => files.Count(f => IsChecked(f.Path));

    public List<BrowserFile> Filter(IEnumerable<BrowserFile> files) => [.. files.Where(f => IsChecked(f.Path))];
}
