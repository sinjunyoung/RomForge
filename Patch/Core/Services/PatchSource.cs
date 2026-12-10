using Patch.Core.Interfaces;

namespace Patch.Core.Services;

public sealed class PatchSource : IDisposable
{
    private const string SevenZipExtension = ".7z";

    private readonly IArchivePatchSource? _archive;

    public PatchFileIndex Index { get; }

    private PatchSource(PatchFileIndex index, IArchivePatchSource? archive)
    {
        Index = index;
        _archive = archive;
    }

    public static PatchSource Open(string path, string[] anchors, CancellationToken ct = default) => Open(path, anchors, false, ct);

    public static PatchSource Open(string path, string[] anchors, bool mergeTiedRoots, CancellationToken ct = default)
    {
        if (!ArchivePatchSourceFactory.IsArchivePath(path))
        {
            string root = (mergeTiedRoots ? PatchFolderResolver.FindMergedPatchRoot(path, anchors) : PatchFolderResolver.FindPatchRoot(path, anchors)) ?? path;
            return new PatchSource(PatchFileIndex.Build(root), null);
        }

        var archive = ArchivePatchSourceFactory.Open(path, null, ct);

        try
        {
            string prefix = (mergeTiedRoots ? ArchivePatchFolderResolver.FindMergedPatchRoot(archive.EntryPaths, anchors) : ArchivePatchFolderResolver.FindPatchRoot(archive.EntryPaths, anchors)) ?? string.Empty;
            return new PatchSource(PatchFileIndex.Build(archive, prefix), archive);
        }
        catch
        {
            archive.Dispose();
            throw;
        }
    }

    public static PatchSource OpenListing(string path, string[] anchors, bool mergeTiedRoots, CancellationToken ct = default)
    {
        var (archivePath, scope) = ArchivePatchSourceFactory.SplitScope(path);

        if (scope.Length > 0 || !ArchivePatchSourceFactory.IsArchivePath(path) || !Path.GetExtension(archivePath).Equals(SevenZipExtension, StringComparison.OrdinalIgnoreCase))
            return Open(path, anchors, mergeTiedRoots, ct);

        List<string> names;

        using (var extractor = CancellableSevenZip.Open(archivePath, null, ct))
            names = [.. extractor.ArchiveFileData.Where(info => !info.IsDirectory).Select(info => info.FileName.Replace('\\', '/'))];

        string prefix = (mergeTiedRoots ? ArchivePatchFolderResolver.FindMergedPatchRoot(names, anchors) : ArchivePatchFolderResolver.FindPatchRoot(names, anchors)) ?? string.Empty;
        string normalizedPrefix = prefix.Length == 0 ? string.Empty : prefix.TrimEnd('/') + "/";
        var relative = names.Where(n => n.StartsWith(normalizedPrefix, StringComparison.OrdinalIgnoreCase) && n.Length > normalizedPrefix.Length).Select(n => n[normalizedPrefix.Length..]);

        return new PatchSource(PatchFileIndex.Build(relative, name => PatchFileRef.FromStream(() => throw new NotSupportedException(name), 0, Path.GetFileName(name))), null);
    }

    public void Dispose() => _archive?.Dispose();
}