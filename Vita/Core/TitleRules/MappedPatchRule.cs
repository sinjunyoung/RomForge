using Vita.Core.Models;

namespace Vita.Core.TitleRules;

internal sealed class MappedPatchRule(string titleId, string patchExtension, string targetPath) : ITitleRule
{
    public string TitleId { get; } = titleId;

    public IReadOnlyList<PatchContainerFile> RewritePatchFiles(ContentCategory category, IReadOnlyList<PatchContainerFile> files)
    {
        if (category == ContentCategory.Addcont)
            return files;

        return [.. files.Select(f => Path.GetExtension(f.Path).Equals(patchExtension, StringComparison.OrdinalIgnoreCase) ? f with { Path = $"{targetPath}{patchExtension}" } : f)];
    }
}