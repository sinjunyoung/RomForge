using Common.Localization;
using Common.Models;
using Common.Services;
using PS3.Core.Services;
using RomForge.Core.Models.PS3;
using RomForge.Core.Services.PSVita;
using System.IO;
using System.Security.Cryptography;
using Vita.Core.Services;

namespace RomForge.Core.Services.PS3;

public static class Ps3PkgDownloadService
{
    private const string RapExtension = ".rap";
    private const int PkgHashTrailerSize = 0x20;

    public static async Task<List<string>> RunAsync(IReadOnlyList<Ps3CatalogItem> items, string outputRoot, Action<string, LogLevel> log, IProgress<ProgressInfo>? progress, CancellationToken ct)
    {
        var targets = items
            .Where(i => !string.IsNullOrWhiteSpace(i.Url))
            .OrderBy(i => i.TitleId, StringComparer.OrdinalIgnoreCase)
            .ThenBy(i => i.Kind)
            .ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (targets.Count == 0)
            throw new InvalidOperationException(Loc.S.ErrNpsNoDownloadable);

        Directory.CreateDirectory(outputRoot);

        var reporter = new ProgressReporter(Loc.S.StatusDownloading, string.Empty, Math.Max(1, targets.Sum(i => i.Size)), progress);
        var outputs = new List<string>();

        for (int i = 0; i < targets.Count; i++)
        {
            ct.ThrowIfCancellationRequested();

            var item = targets[i];
            string finalPath = Utils.GetUniqueFilePath(Path.Combine(outputRoot, BuildFileName(item)));
            string partPath = finalPath + ".part";

            reporter.Label = $"{Loc.S.StatusDownloading} ({i + 1}/{targets.Count}): {item.Name}";

            log(Loc.S.LogNpsDownloadingItem(i + 1, targets.Count, item.Name), LogLevel.Info);

            try
            {
                string hash = await NpsDownloadService.DownloadAsync(item.Url, partPath, reporter.AddProgress, null, ct);

                if (!string.IsNullOrEmpty(item.Sha256) && !hash.Equals(item.Sha256, StringComparison.OrdinalIgnoreCase))
                    log(Loc.S.LogNpsHashMismatch(item.Name), LogLevel.Error);

                if (!string.IsNullOrEmpty(item.Sha1) && !(await ComputeSha1Async(partPath, ct)).Equals(item.Sha1, StringComparison.OrdinalIgnoreCase))
                    log(Loc.S.LogNpsHashMismatch(item.Name), LogLevel.Error);

                File.Move(partPath, finalPath);

                WriteRap(item, finalPath);
            }
            catch
            {
                PkgOutputPaths.DeleteQuietly(partPath);
                throw;
            }

            outputs.Add(finalPath);
        }

        reporter.ForceReport();

        return outputs;
    }

    public static string BuildFileName(Ps3CatalogItem item)
    {
        string name = !string.IsNullOrWhiteSpace(item.ContentId) ? item.ContentId + ".pkg" : GetUrlFileName(item.Url);

        if (!name.EndsWith(".pkg", StringComparison.OrdinalIgnoreCase))
            name = $"{item.TitleId}_{item.Kind}.pkg";

        return Sanitize(name);
    }

    private static async Task<string> ComputeSha1Async(string path, CancellationToken ct)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, FileOptions.SequentialScan | FileOptions.Asynchronous);
        using var sha1 = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);

        long remaining = Math.Max(0, stream.Length - PkgHashTrailerSize);
        byte[] buffer = new byte[1 << 20];

        while (remaining > 0)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, remaining)), ct);

            if (read == 0)
                break;

            sha1.AppendData(buffer, 0, read);
            remaining -= read;
        }

        return Convert.ToHexString(sha1.GetHashAndReset());
    }

    private static void WriteRap(Ps3CatalogItem item, string pkgPath)
    {
        if (string.IsNullOrWhiteSpace(item.ContentId))
            return;

        byte[]? rap = item.HasRap ? Convert.FromHexString(item.Rap!) : Ps3RapStore.FindBundled(item.ContentId);

        if (rap is null)
            return;

        string folder = Path.GetDirectoryName(pkgPath)!;

        File.WriteAllBytes(Path.Combine(folder, Sanitize(item.ContentId) + RapExtension), rap);
    }

    private static string GetUrlFileName(string url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) ? Path.GetFileName(Uri.UnescapeDataString(uri.AbsolutePath)) : string.Empty;

    private static string Sanitize(string name)
    {
        foreach (char c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');

        return name;
    }
}