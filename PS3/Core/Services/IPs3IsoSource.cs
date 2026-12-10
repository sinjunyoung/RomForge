using PS3.Core.Models;

namespace PS3.Core.Services;

public interface IPs3IsoSource
{
    void Copy(Ps3IsoNode file, Stream output, Action<long>? onProgress, CancellationToken ct);

    byte[] ReadAll(Ps3IsoNode file, CancellationToken ct);

    Stream OpenRead(Ps3IsoNode file);
}