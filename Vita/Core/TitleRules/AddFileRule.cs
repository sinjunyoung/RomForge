using Common.Models;
using Vita.Core.Models;

namespace Vita.Core.TitleRules;

internal sealed class AddFileRule(string titleId, params string[] relativePaths) : ITitleRule
{
    public string TitleId { get; } = titleId;

    public long EstimateGeneratedSize(MergeGroup group, OutputTarget target)
        => FindAdditions(group).Sum(a => group.PatchCtx.Accessor.GetFileSize(a.Patch.Raw));

    public async Task<GenerationResult> GenerateFilesAsync(MergeGroup group, OutputTarget target, string tempDirectory, Func<ExpandedFile, Task> emit, Action<long> onBytes, Action<string, LogLevel> log, CancellationToken ct)
    {
        var additions = FindAdditions(group);

        if (additions.Count == 0)
            return default;

        int succeeded = 0;

        foreach (var (relativePath, patch) in additions)
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                byte[] data = group.PatchCtx.Accessor.ReadAllBytes(patch.Raw);

                await emit(new ExpandedFile(relativePath, data));

                succeeded++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log($"{TitleId} {relativePath}: {ex.Message}", LogLevel.Error);

                onBytes(group.PatchCtx.Accessor.GetFileSize(patch.Raw));
            }
        }

        log($"{TitleId} added files: {succeeded}/{additions.Count}", succeeded == additions.Count ? LogLevel.Ok : LogLevel.Error);

        return new GenerationResult(additions.Count, succeeded);
    }

    private List<(string RelativePath, PatchContainerFile Patch)> FindAdditions(MergeGroup group)
    {
        var result = new List<(string, PatchContainerFile)>();

        if (group.Category != ContentCategory.App)
            return result;

        foreach (string relativePath in relativePaths)
        {
            if (group.Index.ContainsKey(relativePath))
                continue;

            string suffix = $"{TitleId}/{relativePath}";
            var patch = group.PatchCtx.Files.FirstOrDefault(f => f.Path.Equals(suffix, StringComparison.OrdinalIgnoreCase) || f.Path.EndsWith("/" + suffix, StringComparison.OrdinalIgnoreCase));

            if (patch is not null)
                result.Add((relativePath, patch));
        }

        return result;
    }
}