using Common.Localization;
using Common.Models;
using Common.Services;
using LibHac.Common;
using LibHac.Common.Keys;
using LibHac.Fs;
using LibHac.Fs.Fsa;
using LibHac.FsSystem;
using LibHac.Ncm;
using LibHac.NSZ;
using LibHac.Tools.Fs;
using LibHac.Tools.FsSystem;
using LibHac.Tools.FsSystem.NcaUtils;
using System.Buffers;
using System.Diagnostics;
using System.IO;
using System.Text;
using Cnmt = LibHac.Tools.Ncm.Cnmt;
using ContentType = LibHac.Ncm.ContentType;

namespace NSW.Core.Services;

public sealed class SwitchBrowserSession : IBrowserSession
{
    private const int BufferSize = 1024 * 1024;

    private readonly List<LocalStorage> _storages = [];
    private readonly List<Stream> _streams = [];
    private readonly List<IFileSystem> _fileSystems = [];
    private readonly Dictionary<string, (IFileSystem Fs, string InnerPath)> _entries = new(StringComparer.Ordinal);
    private readonly List<BrowserFile> _files = [];
    private readonly Dictionary<string, byte[]> _virtualFiles = new(StringComparer.Ordinal);
    private Exception? _firstError;

    private sealed record MetaSource(Cnmt Cnmt, Nca Nca, string NcaId);

    private sealed record NcaRole(Nca Nca, ContentMetaType MetaType, ulong ApplicationId, ulong TitleId, uint Version, byte IdOffset, ContentType Type);

    public string? RootName { get; private set; }

    public IReadOnlyList<BrowserFile> Files { get; private set; } = [];

    private SwitchBrowserSession() { }

    public static SwitchBrowserSession Open(IReadOnlyList<string> paths, KeySet keySet, CancellationToken ct = default)
    {
        var session = new SwitchBrowserSession();

        try
        {
            session.Load(paths, keySet, ct);

            return session;
        }
        catch
        {
            session.Dispose();

            throw;
        }
    }

    public void Save(BrowserFile file, Stream destination, bool decrypted, Action<long>? onProgress)
    {
        if (_virtualFiles.TryGetValue(file.Path, out byte[]? virtualBytes))
        {
            destination.Write(virtualBytes, 0, virtualBytes.Length);

            onProgress?.Invoke(virtualBytes.Length);

            return;
        }

        var (fs, innerPath) = _entries[file.Path];

        using var source = new UniqueRef<IFile>();

        fs.OpenFile(ref source.Ref, innerPath.ToU8Span(), OpenMode.Read).ThrowIfFailure();

        var stream = source.Get.AsStream();
        var pool = ArrayPool<byte>.Shared;
        byte[] buffer = pool.Rent(BufferSize);

        try
        {
            int read;

            while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                destination.Write(buffer, 0, read);

                onProgress?.Invoke(read);
            }
        }
        finally
        {
            pool.Return(buffer);
        }
    }

    public void Dispose()
    {
        foreach (var fs in _fileSystems)
            fs.Dispose();

        _fileSystems.Clear();

        foreach (var stream in _streams)
            stream.Dispose();

        _streams.Clear();

        foreach (var storage in _storages)
            storage.Dispose();

        _storages.Clear();
    }

    private void Load(IReadOnlyList<string> paths, KeySet keySet, CancellationToken ct)
    {
        var containers = new List<IFileSystem>();

        foreach (string path in paths)
        {
            ct.ThrowIfCancellationRequested();

            var storage = new LocalStorage(path, FileAccess.Read);

            _storages.Add(storage);

            var container = storage.OpenFileSystem(keySet, path);

            _fileSystems.Add(container);
            containers.Add(container);
        }

        foreach (var container in containers)
            keySet.RegisterTickets(container);

        var ncas = new Dictionary<string, Nca>(StringComparer.OrdinalIgnoreCase);
        var cnmts = new List<Cnmt>();
        var metas = new List<MetaSource>();

        foreach (var container in containers)
        {
            foreach (var entry in container.EnumerateEntries("/", "*.nc*"))
            {
                ct.ThrowIfCancellationRequested();

                bool isNcz = entry.Name.EndsWith(".ncz", StringComparison.OrdinalIgnoreCase);

                if (entry.Type != DirectoryEntryType.File || (!isNcz && !entry.Name.EndsWith(".nca", StringComparison.OrdinalIgnoreCase)))
                    continue;

                string ncaId = LibHacHelper.ExtractNcaId(entry.Name);

                if (ncas.ContainsKey(ncaId))
                    continue;

                var nca = OpenNca(container, entry.FullPath, isNcz, keySet);

                if (nca is null)
                    continue;

                ncas[ncaId] = nca;

                if (nca.Header.ContentType == NcaContentType.Meta)
                {
                    var read = ReadCnmts(nca);

                    cnmts.AddRange(read);
                    metas.AddRange(read.Select(c => new MetaSource(c, nca, ncaId.ToLowerInvariant())));
                }
            }
        }

        var roles = new List<NcaRole>();

        foreach (var cnmt in cnmts)
        {
            foreach (var content in cnmt.ContentEntries)
            {
                if (ncas.TryGetValue(Convert.ToHexString(content.NcaId).ToLowerInvariant(), out var nca))
                    roles.Add(new NcaRole(nca, cnmt.Type, cnmt.ApplicationTitleId, cnmt.TitleId, cnmt.TitleVersion.Version, content.IdOffset, content.Type));
            }
        }

        AddPrograms(roles, ct);

        AddAuxiliary(roles, ContentType.Control, "control", (b, u) => (u ?? b)!.OpenFileSystem(NcaSectionType.Data, IntegrityCheckLevel.None), ct);
        AddAuxiliary(roles, ContentType.HtmlDocument, "htmldoc", (b, u) => OpenSection(b, u, NcaSectionType.Data), ct);
        AddAuxiliary(roles, ContentType.LegalInformation, "legal", (b, u) => OpenSection(b, u, NcaSectionType.Data), ct);

        AddDlcs(roles, ct);
        AddCnmtXmls(metas, ncas);

        if (_files.Count == 0)
            throw _firstError ?? new InvalidDataException(Loc.S.ErrUnsupportedRomFormat);

        _files.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Path, b.Path));

        Files = _files;

        ulong rootId = cnmts
            .OrderBy(c => c.Type == ContentMetaType.Application ? 0 : c.Type == ContentMetaType.Patch ? 1 : 2)
            .Select(c => c.ApplicationTitleId)
            .FirstOrDefault();

        RootName = rootId == 0 ? null : rootId.ToString("X16");
    }

    private void AddCnmtXmls(List<MetaSource> metas, Dictionary<string, Nca> ncas)
    {
        foreach (var meta in metas)
        {
            try
            {
                byte[] bytes = Encoding.UTF8.GetBytes(CnmtXmlBuilder.Build(meta.Cnmt, meta.Nca, meta.NcaId, ncas));
                string path = $"{meta.NcaId}.cnmt.xml";

                if (_virtualFiles.TryAdd(path, bytes))
                    _files.Add(new BrowserFile(path, bytes.Length, bytes.Length, false));
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"cnmt.xml 생성 실패 ({meta.NcaId}): {ex.Message}");
            }
        }
    }

    private void AddPrograms(List<NcaRole> roles, CancellationToken ct)
    {
        foreach (var group in GroupByProgram(roles, ContentType.Program))
        {
            ct.ThrowIfCancellationRequested();

            var baseNca = Pick(group, ContentMetaType.Application);
            var updateNca = Pick(group, ContentMetaType.Patch);
            var effective = (baseNca ?? updateNca)!;
            string root = (group.Key.ApplicationId + group.Key.IdOffset).ToString("X16");

            TryAdd($"{root}/exefs", () => effective.CanOpenSection(NcaSectionType.Code) ? OpenSection(baseNca, updateNca, NcaSectionType.Code) : null);
            TryAdd($"{root}/romfs", () => effective.CanOpenSection(NcaSectionType.Data) ? OpenSection(baseNca, updateNca, NcaSectionType.Data) : null);
            TryAdd($"{root}/logo", () => effective.CanOpenSection(NcaSectionType.Logo) && IsStandalone(effective, NcaSectionType.Logo) ? effective.OpenFileSystem(NcaSectionType.Logo, IntegrityCheckLevel.None) : null);
        }
    }

    private void AddAuxiliary(List<NcaRole> roles, ContentType type, string folder, Func<Nca?, Nca?, IFileSystem?> open, CancellationToken ct)
    {
        foreach (var group in GroupByProgram(roles, type))
        {
            ct.ThrowIfCancellationRequested();

            var baseNca = Pick(group, ContentMetaType.Application);
            var updateNca = Pick(group, ContentMetaType.Patch);
            var effective = (baseNca ?? updateNca)!;
            string root = $"{(group.Key.ApplicationId + group.Key.IdOffset):X16}/{folder}";

            TryAdd(root, () => effective.CanOpenSection(NcaSectionType.Data) ? open(baseNca, updateNca) : null);
        }
    }

    private void AddDlcs(List<NcaRole> roles, CancellationToken ct)
    {
        var dlcs = roles
            .Where(r => r.MetaType == ContentMetaType.AddOnContent)
            .GroupBy(r => r.TitleId)
            .OrderBy(g => g.Key)
            .Select(g => g.OrderByDescending(r => r.Version).First());

        foreach (var dlc in dlcs)
        {
            ct.ThrowIfCancellationRequested();

            TryAdd($"DLCs/{dlc.TitleId:X16}/romfs", () => dlc.Nca.CanOpenSection(NcaSectionType.Data) ? dlc.Nca.OpenFileSystem(NcaSectionType.Data, IntegrityCheckLevel.None) : null);
        }
    }

    private static IOrderedEnumerable<IGrouping<(ulong ApplicationId, byte IdOffset), NcaRole>> GroupByProgram(List<NcaRole> roles, ContentType type) => roles
        .Where(r => r.Type == type && r.MetaType != ContentMetaType.AddOnContent)
        .GroupBy(r => (r.ApplicationId, r.IdOffset))
        .OrderBy(g => g.Key.ApplicationId)
        .ThenBy(g => g.Key.IdOffset);

    private static Nca? Pick(IEnumerable<NcaRole> group, ContentMetaType type) => group
        .Where(r => r.MetaType == type)
        .OrderByDescending(r => r.Version)
        .FirstOrDefault()?.Nca;

    private void TryAdd(string root, Func<IFileSystem?> open)
    {
        try
        {
            var fs = open();

            if (fs is null)
                return;

            _fileSystems.Add(fs);

            foreach (var entry in fs.EnumerateEntries("/", "*", SearchOptions.RecurseSubdirectories))
            {
                if (entry.Type != DirectoryEntryType.File)
                    continue;

                string fullPath = $"{root}/{entry.FullPath.TrimStart('/')}";

                if (_entries.TryAdd(fullPath, (fs, entry.FullPath)))
                    _files.Add(new BrowserFile(fullPath, entry.Size, entry.Size, false));
            }
        }
        catch (Exception ex)
        {
            _firstError ??= ex;

            Debug.WriteLine($"브라우저 섹션 열기 실패 ({root}): {ex.Message}");
        }
    }

    private static IFileSystem? OpenSection(Nca? baseNca, Nca? updateNca, NcaSectionType section)
    {
        if (baseNca is not null && updateNca is not null)
            return baseNca.OpenFileSystemWithPatch(updateNca, section, IntegrityCheckLevel.None);

        var nca = (baseNca ?? updateNca)!;

        return IsStandalone(nca, section) ? nca.OpenFileSystem(section, IntegrityCheckLevel.None) : null;
    }

    private static bool IsStandalone(Nca nca, NcaSectionType section)
    {
        if (!Nca.TryGetSectionIndexFromType(section, nca.Header.ContentType, out int index))
            return false;

        var fsHeader = nca.GetFsHeader(index);

        return !fsHeader.IsPatchSection() && !fsHeader.ExistsSparseLayer();
    }

    private Nca? OpenNca(IFileSystem container, string fullPath, bool isNcz, KeySet keySet)
    {
        try
        {
            var file = new UniqueRef<IFile>();

            if (container.OpenFile(ref file.Ref, fullPath.ToU8Span(), OpenMode.Read).IsFailure())
                return null;

            Stream stream = file.Release().AsStream();

            _streams.Add(stream);

            return isNcz ? new Ncz(keySet, stream, NczReadMode.Fast) : new Nca(keySet, stream.AsStorage());
        }
        catch (Exception ex)
        {
            _firstError ??= ex;

            Debug.WriteLine($"NCA 열기 실패 ({fullPath}): {ex.Message}");

            return null;
        }
    }

    private static List<Cnmt> ReadCnmts(Nca meta)
    {
        var result = new List<Cnmt>();

        try
        {
            using var metaFs = meta.OpenFileSystem(NcaSectionType.Data, IntegrityCheckLevel.None);

            foreach (var entry in metaFs.EnumerateEntries("/", "*.cnmt"))
            {
                using var file = new UniqueRef<IFile>();

                if (metaFs.OpenFile(ref file.Ref, entry.FullPath.ToU8Span(), OpenMode.Read).IsFailure())
                    continue;

                result.Add(new Cnmt(file.Get.AsStream()));
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"CNMT 파싱 실패: {ex.Message}");
        }

        return result;
    }
}
