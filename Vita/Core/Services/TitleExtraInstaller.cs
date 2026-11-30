using Common.Localization;
using Common.Models;
using Vita.Core.Models;
using Vita.Core.TitleRules;

namespace Vita.Core.Services;

public static class TitleExtraInstaller
{
    private const string TexturesPrefix = "textures/";

    public static int InstallToTexturesFolder(string patchPath, string titleId, string texturesPath, WrittenFileTracker tracker, Action<string, LogLevel> log, CancellationToken ct)
    {
        using var accessor = SourceAccessorFactory.Open(patchPath);

        var extras = Collect(accessor, titleId);

        if (extras.Count == 0)
            return 0;

        using var sink = new FolderDecryptSink(texturesPath, tracker);

        foreach (var extra in extras)
        {
            ct.ThrowIfCancellationRequested();

            string relative = extra.TargetPath.StartsWith(TexturesPrefix, StringComparison.OrdinalIgnoreCase) ? extra.TargetPath[TexturesPrefix.Length..] : extra.TargetPath;

            using var stream = sink.Open(relative);

            accessor.CopyTo(extra.Raw, stream);
        }

        log(Loc.S.LogPsvPatchExtraFilesInstalled(titleId, extras.Count, texturesPath), LogLevel.Ok);

        return extras.Count;
    }

    public static bool HasExtraFiles(string patchPath, string titleId)
    {
        using var accessor = SourceAccessorFactory.Open(patchPath);

        return Collect(accessor, titleId).Count > 0;
    }

    private static List<ExtraPatchFile> Collect(ISourceAccessor accessor, string titleId)
    {
        var files = accessor.EnumerateAllFiles().Select(raw => new PatchContainerFile(PatchShared.NormalizeZipPath(raw), raw)).ToList();

        return [.. TitleRuleRegistry.SelectExtraFiles(titleId, files).Where(e => !e.TargetPath.Split('/').Contains(".."))];
    }
}