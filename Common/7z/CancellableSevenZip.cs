using SevenZip;
using System.Text.RegularExpressions;

namespace Patch.Core.Services;

public static partial class CancellableSevenZip
{
    private const int MaxSolidStreamedFiles = 3;

    [GeneratedRegex(@"\.\d{3,}$")]
    private static partial Regex VolumeRegex();

    public static SevenZipExtractor Open(string path, string? password, CancellationToken ct)
    {
        NativeSevenZip.EnsureInitialized();

        if (VolumeRegex().IsMatch(path))
            return string.IsNullOrEmpty(password) ? new SevenZipExtractor(path) : new SevenZipExtractor(path, password);

        var stream = new CancellableReadStream(path, ct);

        try
        {
            return string.IsNullOrEmpty(password) ? new SevenZipExtractor(stream, false) : new SevenZipExtractor(stream, password, false);
        }
        catch
        {
            stream.Dispose();

            throw;
        }
    }

    public static void ExtractArchive(SevenZipExtractor extractor, string directory, CancellationToken ct, Action<int>? onPercent = null) => ExtractFiles(extractor, directory, [.. extractor.ArchiveFileData.Select(info => info.Index)], ct, onPercent);

    public static void ExtractFiles(SevenZipExtractor extractor, string directory, int[] indexes, CancellationToken ct, Action<int>? onPercent = null)
    {
        ct.ThrowIfCancellationRequested();

        if (extractor.IsSolid && indexes.Length > MaxSolidStreamedFiles)
        {
            ExtractToDirectory(extractor, directory, indexes, ct, onPercent);

            return;
        }

        var byIndex = extractor.ArchiveFileData.ToDictionary(info => info.Index);
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        long total = indexes.Sum(index => byIndex[index].IsDirectory ? 0L : (long)byIndex[index].Size);
        long done = 0;
        int lastPercent = -1;

        foreach (int index in indexes)
        {
            ct.ThrowIfCancellationRequested();

            var info = byIndex[index];
            string path = Path.GetFullPath(Path.Combine(root, info.FileName.Replace('/', Path.DirectorySeparatorChar)));

            if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(info.FileName);

            if (info.IsDirectory)
            {
                Directory.CreateDirectory(path);

                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);

            using var output = new CancellableWriteStream(path, ct, written =>
            {
                done += written;

                if (onPercent is null || total <= 0)
                    return;

                int percent = (int)Math.Min(100, done * 100 / total);

                if (percent == lastPercent)
                    return;

                lastPercent = percent;
                onPercent(percent);
            });

            try
            {
                extractor.ExtractFile(index, output);
            }
            catch when (ct.IsCancellationRequested)
            {
                throw new OperationCanceledException(ct);
            }
        }

        ct.ThrowIfCancellationRequested();
    }

    private static void ExtractToDirectory(SevenZipExtractor extractor, string directory, int[] indexes, CancellationToken ct, Action<int>? onPercent)
    {
        void OnFileEvent(object? sender, FileInfoEventArgs e)
        {
            if (ct.IsCancellationRequested)
                e.Cancel = true;
        }

        void OnExtracting(object? sender, ProgressEventArgs e) => onPercent?.Invoke(e.PercentDone);

        extractor.FileExtractionStarted += OnFileEvent;
        extractor.FileExtractionFinished += OnFileEvent;
        extractor.Extracting += OnExtracting;

        try
        {
            extractor.ExtractFiles(directory, indexes);
        }
        catch when (ct.IsCancellationRequested)
        {
            throw new OperationCanceledException(ct);
        }
        finally
        {
            extractor.FileExtractionStarted -= OnFileEvent;
            extractor.FileExtractionFinished -= OnFileEvent;
            extractor.Extracting -= OnExtracting;
        }

        ct.ThrowIfCancellationRequested();
    }

    private sealed class CancellableReadStream(string path, CancellationToken ct) : FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.RandomAccess)
    {
        public override int Read(byte[] buffer, int offset, int count)
        {
            ct.ThrowIfCancellationRequested();

            return base.Read(buffer, offset, count);
        }

        public override int Read(Span<byte> buffer)
        {
            ct.ThrowIfCancellationRequested();

            return base.Read(buffer);
        }
    }

    private sealed class CancellableWriteStream(string path, CancellationToken ct, Action<int> onWritten) : FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, FileOptions.SequentialScan)
    {
        public override void Write(byte[] buffer, int offset, int count)
        {
            ct.ThrowIfCancellationRequested();
            base.Write(buffer, offset, count);
            onWritten(count);
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            ct.ThrowIfCancellationRequested();
            base.Write(buffer);
            onWritten(buffer.Length);
        }
    }
}
