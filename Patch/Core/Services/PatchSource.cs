using Patch.Core.Interfaces;

namespace Patch.Core.Services;

public sealed class PatchSource : IDisposable
{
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

    public void Dispose() => _archive?.Dispose();
}