using Common.Models;
using RomForge.Core.Models.PSVita;

namespace RomForge.Core.Services.PSVita.PatchHosts;

public interface IPatchHostDownloader
{
    bool CanHandle(string url);

    Task DownloadAsync(PatchLink patchLink, string destinationPath, PatchDownloadProgress progress, Action<string, LogLevel> log, CancellationToken ct);
}