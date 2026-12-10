using PS3.Core.Models;

namespace PS3.Core.Services;

public sealed class Ps3IsoFolderSource : IPs3IsoSource
{
    private const int CopyChunkSize = 1024 * 1024;

    public void Copy(Ps3IsoNode file, Stream output, Action<long>? onProgress, CancellationToken ct)
    {
        using var source = new FileStream(file.SourcePath, FileMode.Open, FileAccess.Read, FileShare.Read, CopyChunkSize, FileOptions.SequentialScan);

        Ps3IsoStreamCopier.Copy(source, file.Size, output, onProgress, file.SourcePath, ct);
    }

    public Stream OpenRead(Ps3IsoNode file) => new FileStream(file.SourcePath, FileMode.Open, FileAccess.Read, FileShare.Read, CopyChunkSize, FileOptions.SequentialScan);

    public byte[] ReadAll(Ps3IsoNode file, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return File.ReadAllBytes(file.SourcePath);
    }
}