using Common.Models;
using Vita.Core.Models;

namespace Vita.Core.TitleRules;

internal sealed class CpkMemberRule(string titleId) : ITitleRule
{
    public string TitleId { get; } = titleId;

    public IReadOnlyList<PatchContainerFile> RewritePatchFiles(ContentCategory category, IReadOnlyList<PatchContainerFile> files)
        => [.. files.Where(f => !IsPayload(f.Path))];

    public long EstimateGeneratedSize(MergeGroup group, OutputTarget target)
    {
        if (group.Category != ContentCategory.App)
            return 0;

        try
        {
            var manifest = CpkMemberManifest.Find(group, TitleId);

            return manifest is null ? 0 : manifest.Archives.Sum(a => a.Bytes) + manifest.Members.Sum(m => m.TargetBytes);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return 0;
        }
    }

    public async Task<GenerationResult> GenerateFilesAsync(MergeGroup group, OutputTarget target, string tempDirectory, Func<ExpandedFile, Task> emit, Action<long> onBytes, Action<string, LogLevel> log, CancellationToken ct)
    {
        if (group.Category != ContentCategory.App)
            return default;

        CpkMemberManifest? manifest;

        try
        {
            manifest = CpkMemberManifest.Find(group, TitleId);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log($"{TitleId} manifest: {ex.Message}", LogLevel.Error);

            return new GenerationResult(1, 0);
        }

        if (manifest is null)
            return default;

        return await new CpkMemberGenerator(TitleId, group, manifest, emit, onBytes, log).GenerateAsync(tempDirectory, ct);
    }

    private static bool IsPayload(string path)
        => path.Equals("manifest.json", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith("/manifest.json", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("deltas/", StringComparison.OrdinalIgnoreCase)
            || path.Contains("/deltas/", StringComparison.OrdinalIgnoreCase);
}