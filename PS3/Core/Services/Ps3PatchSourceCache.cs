using Common.Localization;
using Common.Models;
using Common.Services;
using System.Buffers;

namespace PS3.Core.Services;

public sealed class Ps3PatchSourceCache(string root) : IDisposable
{
    private const string FolderPrefix = "romforge_ps3_";
    private const int CopyChunkSize = 1024 * 1024;
    private const long MinCachedLength = 128L * 1024 * 1024;

    private string? _directory;
    private int _count;

    public Func<Stream> Prepare(Func<Stream> open, long length, IProgress<ProgressInfo>? progress, CancellationToken ct)
    {
        if (length < MinCachedLength)
            return open;

        using (var probe = open())
        {
            if (probe is FileStream)
                return open;
        }

        _directory ??= Directory.CreateDirectory(Path.Combine(root, FolderPrefix + Guid.NewGuid().ToString("N"))).FullName;

        string path = Path.Combine(_directory, (_count++).ToString("D4") + ".bin");
        var report = progress is null || length <= 0 ? null : new ProgressReporter(Loc.S.StatusLoadingSource, string.Empty, length, progress).CreateAction();
        var buffer = ArrayPool<byte>.Shared.Rent(CopyChunkSize);

        try
        {
            using var source = open();
            using var target = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, CopyChunkSize);
            long done = 0;

            while (done < length)
            {
                ct.ThrowIfCancellationRequested();

                int read = source.Read(buffer, 0, (int)Math.Min(CopyChunkSize, length - done));

                if (read <= 0)
                    throw new EndOfStreamException();

                target.Write(buffer, 0, read);
                done += read;
                report?.Invoke(done, length);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        return () => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.RandomAccess);
    }

    public void Dispose()
    {
        if (_directory is null)
            return;

        try
        {
            Directory.Delete(_directory, true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}