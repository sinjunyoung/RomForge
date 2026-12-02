using Common.Localization;
using Patch.Core.Interfaces;
using Patch.Core.Models;
using SevenZip;

namespace Patch.Core.Services;

public sealed class SevenZipArchivePatchSource : IArchivePatchSource
{
    private readonly string _tempDir;
    private readonly Dictionary<string, ArchiveFileInfo> _byKey = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _extractedPaths = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<string> EntryPaths { get; }

    public bool SupportsCheapRepeatedOpen => true;

    public SevenZipArchivePatchSource(string path, string? password = null, CancellationToken ct = default)
    {
        NativeSevenZip.EnsureInitialized();

        _tempDir = Path.Combine(Path.GetDirectoryName(path)!, "romforge_7z_" + Guid.NewGuid().ToString("N"));

        try
        {
            using var extractor = CancellableSevenZip.Open(path, password, ct);

            foreach (var info in extractor.ArchiveFileData)
            {
                if (info.IsDirectory)
                    continue;

                _byKey[info.FileName.Replace('\\', '/')] = info;
            }

            if (_byKey.Count == 0)
                throw new InvalidOperationException(Loc.S.ErrArchiveEmpty);

            Directory.CreateDirectory(_tempDir);

            int[] allIndexes = [.. _byKey.Values.Select(info => (int)info.Index)];
            CancellableSevenZip.ExtractFiles(extractor, _tempDir, allIndexes, ct);

            foreach (var kvp in _byKey)
            {
                string relativePath = kvp.Key.Replace('/', Path.DirectorySeparatorChar);
                string destPath = Path.Combine(_tempDir, relativePath);

                if (File.Exists(destPath))
                    _extractedPaths[kvp.Key] = destPath;
            }
        }
        catch (Exception ex)
        {
            DeleteTempDir();

            if (ex is InvalidOperationException or ArchivePasswordRequiredException or OperationCanceledException)
                throw;

            throw new ArchivePasswordRequiredException(path);
        }

        EntryPaths = [.. _byKey.Keys];
    }

    private string ExtractToDisk(string key)
    {
        if (_extractedPaths.TryGetValue(key, out var cached))
            return cached;

        throw new FileNotFoundException(Loc.S.ErrArchivePathNotFound(key));
    }

    public IArchivePatchEntry? FindEntry(string path)
    {
        if (!_byKey.TryGetValue(path, out var info))
            return null;

        return new Entry(this, info, path);
    }

    public void Dispose() => DeleteTempDir();

    private void DeleteTempDir()
    {
        try
        {
            if (Directory.Exists(_tempDir))
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                Directory.Delete(_tempDir, recursive: true);
            }
        }
        catch { }
    }

    private sealed class Entry(SevenZipArchivePatchSource owner, ArchiveFileInfo info, string fullPath) : IArchivePatchEntry
    {
        public string FullPath => fullPath;

        public long Length => (long)info.Size;

        public Stream Open()
        {
            var diskPath = owner.ExtractToDisk(fullPath);

            return new FileStream(diskPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        }
    }
}