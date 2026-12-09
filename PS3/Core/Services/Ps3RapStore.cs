using System.IO.Compression;

namespace PS3.Core.Services;

public static class Ps3RapStore
{
    public const int RapSize = 16;

    private const string ArchiveName = "raps.zip";

    public static byte[]? Find(string pkgPath, string contentId)
    {
        if (string.IsNullOrWhiteSpace(contentId))
            return null;

        string rapName = contentId + ".rap";
        string? folder = Path.GetDirectoryName(Path.GetFullPath(pkgPath));

        if (folder is not null)
        {
            var rap = FindInFolder(folder, rapName) ?? FindInArchive(Path.Combine(folder, ArchiveName), rapName);

            if (rap is not null)
                return rap;
        }

        return FindInArchive(Path.Combine(AppContext.BaseDirectory, ArchiveName), rapName);
    }

    private static byte[]? FindInFolder(string folder, string rapName)
    {
        try
        {
            var options = new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive };
            string? path = Directory.EnumerateFiles(folder, rapName, options).FirstOrDefault();

            if (path is null)
                return null;

            var bytes = File.ReadAllBytes(path);

            return bytes.Length == RapSize ? bytes : null;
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