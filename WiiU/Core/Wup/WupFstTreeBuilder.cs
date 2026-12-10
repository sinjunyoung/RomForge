using Common.Localization;
using WiiU.Core.Models;

namespace WiiU.Core.Wup;

internal static class WupFstTreeBuilder
{
    public static WupFstNode Build(IReadOnlyList<WupFileEntry> files, CancellationToken ct)
    {
        var root = new WupFstNode(string.Empty, null, "/");
        var directories = new Dictionary<string, WupFstNode>(StringComparer.Ordinal) { [string.Empty] = root };
        var seenPaths = new HashSet<string>(StringComparer.Ordinal);

        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();

            string relativePath = NormalizePath(file.RelativePath);

            if (!seenPaths.Add(relativePath))
                throw new InvalidOperationException(Loc.S.ErrDuplicatePathCaseSensitive(relativePath));

            if (file.Length > uint.MaxValue)
                throw new InvalidDataException(Loc.S.ErrWupFileTooLarge(relativePath));

            int slash = relativePath.LastIndexOf('/');
            WupFstNode parent = GetOrCreateDirectory(directories, slash < 0 ? string.Empty : relativePath[..slash]);

            parent.Add(new WupFstNode(relativePath[(slash + 1)..], file, "/" + relativePath));
        }

        Sort(root);

        return root;
    }

    public static string NormalizePath(string path) => path.Replace('\\', '/').Trim('/');

    private static WupFstNode GetOrCreateDirectory(Dictionary<string, WupFstNode> directories, string path)
    {
        if (directories.TryGetValue(path, out var existing))
            return existing;

        int slash = path.LastIndexOf('/');
        WupFstNode parent = GetOrCreateDirectory(directories, slash < 0 ? string.Empty : path[..slash]);
        var directory = new WupFstNode(path[(slash + 1)..], null, "/" + path + "/");

        parent.Add(directory);
        directories[path] = directory;

        return directory;
    }

    private static void Sort(WupFstNode directory)
    {
        directory.Children.Sort(Compare);

        foreach (var child in directory.Children)
        {
            if (child.IsDirectory)
                Sort(child);
        }
    }

    private static int Compare(WupFstNode a, WupFstNode b)
    {
        if (a.IsDirectory != b.IsDirectory)
            return a.IsDirectory ? 1 : -1;

        int result = StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);

        return result != 0 ? result : StringComparer.Ordinal.Compare(a.Name, b.Name);
    }
}