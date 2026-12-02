using Common.Localization;
using Patch.Core.Interfaces;

namespace Patch.Core.Services;

public static class ArchivePatchSourceFactory
{
    private static readonly string[] SupportedExtensions = [".zip", ".7z"];

    public const string ScopeSeparator = "::";

    public static bool IsArchivePath(string? path)
    {
        if (string.IsNullOrEmpty(path))
            return false;

        string archivePath = SplitScope(path).ArchivePath;

        return File.Exists(archivePath) && SupportedExtensions.Contains(Path.GetExtension(archivePath), StringComparer.OrdinalIgnoreCase);
    }

    public static (string ArchivePath, string Scope) SplitScope(string path)
    {
        int idx = path.IndexOf(ScopeSeparator, StringComparison.Ordinal);
        return idx < 0 ? (path, string.Empty) : (path[..idx], path[(idx + ScopeSeparator.Length)..]);
    }

    public static string CombineScope(string archivePath, string scope) => string.IsNullOrEmpty(scope) ? archivePath : $"{archivePath}{ScopeSeparator}{scope}";

    public static IArchivePatchSource Open(string path, string? password = null, CancellationToken ct = default) => new NestedArchivePatchSource(OpenRaw(path, password, ct), ct: ct);

    internal static IArchivePatchSource OpenRaw(string path, string? password = null, CancellationToken ct = default)
    {
        var (archivePath, scope) = SplitScope(path);
        string ext = Path.GetExtension(archivePath);

        IArchivePatchSource baseArchive = string.Equals(ext, ".7z", StringComparison.OrdinalIgnoreCase) ? new SevenZipArchivePatchSource(archivePath, password, ct) : string.Equals(ext, ".zip", StringComparison.OrdinalIgnoreCase)
            ? new ZipArchivePatchSource(archivePath, password) : throw new NotSupportedException(Loc.S.ErrUnsupportedArchiveType(ext));

        return scope.Length == 0 ? baseArchive : new ScopedArchivePatchSource(baseArchive, scope);
    }
}