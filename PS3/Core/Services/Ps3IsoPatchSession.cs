using Common.Models;
using PS3.Core.Models;

namespace PS3.Core.Services;

public sealed class Ps3IsoPatchSession : IDisposable
{
    private const string PackageExtension = ".pkg";

    private readonly List<IDisposable> _parts = [];
    private readonly Ps3PatchSourceCache _cache;

    private Ps3IsoPatchSession(string tempRoot) => _cache = new Ps3PatchSourceCache(tempRoot);

    public static bool IsPackage(string path) => Path.GetExtension(path).Equals(PackageExtension, StringComparison.OrdinalIgnoreCase);

    public static Ps3IsoPatchSession Apply(Ps3IsoNode root, IPs3IsoSource source, IReadOnlyList<string> patchPaths, string tempRoot, IProgress<ProgressInfo>? progress, Action<string, LogLevel>? log, CancellationToken ct)
    {
        var session = new Ps3IsoPatchSession(tempRoot);

        try
        {
            foreach (string path in patchPaths)
            {
                ct.ThrowIfCancellationRequested();

                IDisposable? part = IsPackage(path) ? Ps3PkgOverlayApplier.Apply(root, source, path, log, ct) : Ps3IsoPatchApplier.Apply(root, source, path, session._cache, progress, log, ct);

                if (part is not null)
                    session._parts.Add(part);
            }

            return session;
        }
        catch
        {
            session.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        foreach (var part in _parts)
            part.Dispose();

        _cache.Dispose();
    }
}