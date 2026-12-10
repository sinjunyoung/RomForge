using Common.Services;
using PS3.Core.Models;

namespace PS3.Core.Services;

public sealed class Ps3IsoImageSource(IsoReader reader) : IPs3IsoSource
{
    public void Copy(Ps3IsoNode file, Stream output, Action<long>? onProgress, CancellationToken ct)
    {
        var entry = file.SourceEntry ?? throw new InvalidOperationException(file.Name);

        ct.ThrowIfCancellationRequested();

        reader.CopyTo(entry, output, read =>
        {
            ct.ThrowIfCancellationRequested();
            onProgress?.Invoke(read);
        });
    }

    public Stream OpenRead(Ps3IsoNode file) => new IsoEntryStream(reader, file.SourceEntry ?? throw new InvalidOperationException(file.Name));

    public byte[] ReadAll(Ps3IsoNode file, CancellationToken ct)
    {
        var entry = file.SourceEntry ?? throw new InvalidOperationException(file.Name);

        using var memory = new MemoryStream(checked((int)entry.Size));

        reader.CopyTo(entry, memory, _ => ct.ThrowIfCancellationRequested());

        return memory.ToArray();
    }
}