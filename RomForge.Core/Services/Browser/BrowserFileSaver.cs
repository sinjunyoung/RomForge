using Common.Localization;
using Common.Models;
using Common.Services;
using System.IO;

namespace RomForge.Core.Services.Browser;

public static class BrowserFileSaver
{
    public static List<(BrowserFile File, string Destination)> PlanFolder(IEnumerable<BrowserFile> files, string basePrefix, string folder)
    {
        string root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var jobs = new List<(BrowserFile File, string Destination)>();

        foreach (var file in files)
        {
            string destination = Path.Combine(folder, file.Path[basePrefix.Length..].Replace('/', Path.DirectorySeparatorChar));

            if (!Path.GetFullPath(destination).StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(Loc.S.ErrUnsafePathInArchive(file.Path));

            jobs.Add((file, destination));
        }

        return jobs;
    }

    public static void Write(IBrowserSession session, IReadOnlyList<(BrowserFile File, string Destination)> jobs, bool decrypted, IProgress<ProgressInfo> progress, CancellationToken ct)
    {
        bool decrypting = decrypted && jobs.Any(j => j.File.IsEncrypted);
        long total = jobs.Sum(j => decrypted ? j.File.Size : j.File.RawSize);
        var reporter = new ProgressReporter(decrypting ? Loc.S.StatusDecrypting : Loc.S.StatusExtracting, string.Empty, total, progress);

        foreach (var (file, destination) in jobs)
        {
            ct.ThrowIfCancellationRequested();
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);

            bool completed = false;

            try
            {
                using (var stream = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None, 1024 * 1024))
                {
                    session.Save(file, stream, decrypted, delta =>
                    {
                        ct.ThrowIfCancellationRequested();
                        reporter.AddProgress(delta);
                    });
                }

                completed = true;
            }
            finally
            {
                if (!completed)
                    TryDelete(destination);
            }
        }

        reporter.ForceReport();
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch { }
    }
}