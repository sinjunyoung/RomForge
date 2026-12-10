namespace Patch.Core.Services;

public static class PatchFolderResolver
{
    public static string? FindSubDir(string? patchRoot, string folderName)
    {
        if (string.IsNullOrEmpty(patchRoot) || !Directory.Exists(patchRoot))
            return null;

        string direct = Path.Combine(patchRoot, folderName);

        if (Directory.Exists(direct))
            return direct;

        var queue = new Queue<string>();

        queue.Enqueue(patchRoot);

        while (queue.Count > 0)
        {
            string current = queue.Dequeue();
            string[] subDirs;

            try 
            { 
                subDirs = Directory.GetDirectories(current); 
            }
            catch 
            {
                continue;
            }

            foreach (string dir in subDirs)
            {
                if (string.Equals(Path.GetFileName(dir), folderName, StringComparison.OrdinalIgnoreCase))
                    return dir;

                queue.Enqueue(dir);
            }
        }

        return null;
    }

    public static string? FindPatchRoot(string? patchRoot, params string[] anchorNames)
    {
        if (string.IsNullOrEmpty(patchRoot) || !Directory.Exists(patchRoot))
            return null;

        bool HasAnchor(string dir) => anchorNames.Any(name => Directory.Exists(Path.Combine(dir, name)));

        if (HasAnchor(patchRoot))
            return patchRoot;

        var queue = new Queue<string>();

        queue.Enqueue(patchRoot);

        while (queue.Count > 0)
        {
            string current = queue.Dequeue();
            string[] subDirs;

            try 
            { 
                subDirs = Directory.GetDirectories(current); 
            }
            catch 
            { 
                continue; 
            }

            foreach (string dir in subDirs)
            {
                if (HasAnchor(dir))
                    return dir;

                queue.Enqueue(dir);
            }
        }

        return null;
    }

    public static string? FindMergedPatchRoot(string? patchRoot, params string[] anchorNames)
    {
        if (string.IsNullOrEmpty(patchRoot) || !Directory.Exists(patchRoot))
            return null;

        bool HasAnchor(string dir) => anchorNames.Any(name => Directory.Exists(Path.Combine(dir, name)));

        if (HasAnchor(patchRoot))
            return patchRoot;

        var level = new List<string> { patchRoot };

        while (level.Count > 0)
        {
            var next = new List<string>();
            var found = new List<string>();

            foreach (string current in level)
            {
                string[] subDirs;

                try
                {
                    subDirs = Directory.GetDirectories(current);
                }
                catch
                {
                    continue;
                }

                foreach (string dir in subDirs)
                {
                    if (HasAnchor(dir))
                        found.Add(dir);
                    else
                        next.Add(dir);
                }
            }

            if (found.Count > 0)
                return CommonParent(found);

            level = next;
        }

        return null;
    }

    private static string CommonParent(List<string> dirs)
    {
        if (dirs.Count == 1)
            return dirs[0];

        char[] separators = [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar];
        var common = dirs[0].Split(separators);
        int length = common.Length;

        foreach (string dir in dirs.Skip(1))
        {
            var parts = dir.Split(separators);
            int i = 0;

            while (i < length && i < parts.Length && string.Equals(common[i], parts[i], StringComparison.OrdinalIgnoreCase))
                i++;

            length = i;
        }

        return string.Join(Path.DirectorySeparatorChar, common.Take(length));
    }
}