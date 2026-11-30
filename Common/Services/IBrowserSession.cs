using Common.Models;

namespace Common.Services;

public interface IBrowserSession : IDisposable
{
    string? RootName { get; }

    IReadOnlyList<BrowserFile> Files { get; }

    void Save(BrowserFile file, Stream destination, bool decrypted, Action<long>? onProgress);
}
