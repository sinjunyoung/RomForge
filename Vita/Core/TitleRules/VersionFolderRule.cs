using Vita.Core.Models;
using Vita.Core.Services;

namespace Vita.Core.TitleRules;

internal sealed class VersionFolderRule(string titleId, string updateMarkerPath, string baseFolder, string updateFolder) : ITitleRule
{
    public string TitleId { get; } = titleId;

    public IReadOnlyList<PatchContainerFile> RewritePatchFiles(ContentCategory category, IReadOnlyList<PatchContainerFile> files, ISourceAccessor accessor, IReadOnlyCollection<string> targetPaths)
    {
        if (category == ContentCategory.Addcont)
            return files;

        bool updated = targetPaths.Contains(updateMarkerPath, StringComparer.OrdinalIgnoreCase);
        string unused = updated ? baseFolder : updateFolder;

        return [.. files.Where(f => !IsUnder(f.Path, unused))];
    }

    private static bool IsUnder(string path, string folder)
        => path.StartsWith($"{folder}/", StringComparison.OrdinalIgnoreCase) || path.Contains($"/{folder}/", StringComparison.OrdinalIgnoreCase);
}