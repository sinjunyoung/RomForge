using System.IO.Compression;

namespace PS3.Core.Services;

public static class Ps3RapStore
{
    public const int RapSize = 16;

    private const string ArchiveName = "raps.zip";

    public static byte[]? Find(string pkgPath, string contentId, string? rapPath = null)
    {
        if (string.IsNullOrWhiteSpace(contentId))
            return null;

        string rapName = contentId + ".rap";

        if (!string.IsNullOrWhiteSpace(rapPath))
        {
            var specified = FindSpecified(rapPath.Trim().Trim('"'), rapName);

            if (specified is not null)
                return specified;
        }
        string? folder = Path.GetDirectoryName(Path.GetFullPath(pkgPath));

        if (folder is not null)
        {
            var rap = FindInFolder(folder, rapName) ?? FindInArchive(Path.Combine(folder, ArchiveName), rapName);

            if (rap is not null)
                return rap;
        }

        return FindBundled(contentId);
    }

    public static string? Locate(string pkgPath, string contentId)
    {
        if (string.IsNullOrWhiteSpace(contentId))
            return null;

        string rapName = contentId + ".rap";
        string? folder = Path.GetDirectoryName(Path.GetFullPath(pkgPath));

        if (folder is not null)
        {
            if (FindRapFile(folder, rapName) is { } file)
                return file;

            string archive = Path.Combine(folder, ArchiveName);

            if (FindInArchive(archive, rapName) is not null)
                return archive;
        }

        string bundled = Path.Combine(AppContext.BaseDirectory, ArchiveName);

        return FindInArchive(bundled, rapName) is not null ? bundled : null;
    }

    public static byte[]? FindBundled(string contentId) => string.IsNullOrWhiteSpace(contentId) ? null : FindInArchive(Path.Combine(AppContext.BaseDirectory, ArchiveName), contentId + ".rap");

    private static byte[]? FindSpecified(string path, string rapName)
    {
        if (Directory.Exists(path))
            return FindInFolder(path, rapName) ?? FindInArchive(Path.Combine(path, ArchiveName), rapName);

        if (!File.Exists(path))
            return null;

        if (path.EndsWith(".rap", StringComparison.OrdinalIgnoreCase))
            return ReadRapFile(path);

        return FindInArchive(path, rapName);
    }

    private static byte[]? ReadRapFile(string path)
    {
        try
        {
            var bytes = File.ReadAllBytes(path);

            return bytes.Length == RapSize ? bytes : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static byte[]? FindInFolder(string folder, string rapName) => FindRapFile(folder, rapName) is { } path ? ReadRapFile(path) : null;

    private static string? FindRapFile(string folder, string rapName)
    {
        try
        {
            var options = new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive };

            return Directory.EnumerateFiles(folder, rapName, options).FirstOrDefault(p => new FileInfo(p).Length == RapSize);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static byte[]? FindInArchive(string archivePath, string rapName)
    {
        if (!File.Exists(archivePath))
            return null;

        try
        {
            using var archive = ZipFile.OpenRead(archivePath);
            var entry = archive.Entries.FirstOrDefault(e => string.Equals(Path.GetFileName(e.FullName), rapName, StringComparison.OrdinalIgnoreCase));

            if (entry is null || entry.Length != RapSize)
                return null;

            using var stream = entry.Open();
            var bytes = new byte[RapSize];

            stream.ReadExactly(bytes);

            return bytes;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}