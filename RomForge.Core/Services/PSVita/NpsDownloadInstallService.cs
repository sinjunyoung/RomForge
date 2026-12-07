using Common.Models;
using Vita.Core.Models;
using Vita.Core.Services;
using RomForge.Core.Models.PSVita;

namespace RomForge.Core.Services.PSVita;

public static class NpsDownloadInstallService
{
    public static async Task<int> RunAsync(IReadOnlyList<NpsCatalogItem> items, OutputTarget target, string targetPath, EmulatorTarget? emulator, Action<string, LogLevel> log, IProgress<ProgressInfo>? progress, CancellationToken ct)
    {
        string destination = InstallDestination.Resolve(target, targetPath, emulator, log);
        var tracker = new WrittenFileTracker();

        try
        {
            var outputs = await NpsDownloadConvertService.RunAsync(items, destination, PkgConvertOutput.Direct, target, log, progress, ct, tracker);

            tracker.Commit();

            return outputs.Count;
        }
        catch
        {
            InstallRollback.Run(tracker, log);
            throw;
        }
        finally
        {
            InstallWorkspace.DeleteRootIfEmpty();
        }
    }
}