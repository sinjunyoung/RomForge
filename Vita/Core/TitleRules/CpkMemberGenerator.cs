using Common.Models;
using Patch.Core;
using Vita.Core.Models;
using Vita.Core.Services;

namespace Vita.Core.TitleRules;

internal sealed class CpkMemberGenerator(string titleId, MergeGroup group, CpkMemberManifest manifest, Func<ExpandedFile, Task> emit, Action<long> onBytes, Action<string, LogLevel> log)
{
    private const string OutputRoot = "data/vita";

    private readonly Dictionary<string, PatchContainerFile> _patches = BuildPatchMap(group);

    public async Task<GenerationResult> GenerateAsync(string tempDirectory, CancellationToken ct)
    {
        int succeeded = 0;

        for (int index = 0; index < manifest.Archives.Count; index++)
            succeeded += await ApplyArchiveAsync(index, tempDirectory, ct);

        int total = manifest.Members.Count;

        if (succeeded == total)
        {
            foreach (var archive in manifest.Archives)
                await emit(new ExpandedFile(PatchShared.NormalizeZipPath(archive.Path), []));
        }

        log($"{titleId} members: {succeeded}/{total} files generated", succeeded == total ? LogLevel.Ok : LogLevel.Error);

        return new GenerationResult(total, succeeded);
    }

    private async Task<int> ApplyArchiveAsync(int index, string tempDirectory, CancellationToken ct)
    {
        var info = manifest.Archives[index];
        var members = manifest.Members.Where(m => m.Archive == index).OrderBy(m => m.Offset).ToList();

        DecryptedArchiveFile archive;

        try
        {
            archive = await DecryptedArchiveFile.ExtractAsync(group, PatchShared.NormalizeZipPath(info.Path), tempDirectory, onBytes, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log($"{titleId} {info.Path}: {ex.Message}", LogLevel.Error);

            onBytes(members.Sum(m => m.TargetBytes));

            return 0;
        }

        using (archive)
        {
            string actual = await Task.Run(archive.ComputeSha256, ct);

            if (!actual.Equals(info.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                log($"{titleId} {info.Path}: unsupported source archive (sha256 {actual})", LogLevel.Error);

                onBytes(members.Sum(m => m.TargetBytes));

                return 0;
            }

            int succeeded = 0;

            foreach (var member in members)
            {
                ct.ThrowIfCancellationRequested();

                if (await ApplyAsync(member, archive, ct))
                    succeeded++;
            }

            return succeeded;
        }
    }

    private async Task<bool> ApplyAsync(CpkMember member, DecryptedArchiveFile archive, CancellationToken ct)
    {
        try
        {
            byte[] source = archive.ReadRange(member.Offset, checked((int)member.SourceBytes));
            byte[] output = source;

            if (member.Delta is null)
            {
                Sha256Hex.Require("member", output, member.TargetBytes, member.TargetSha256);
            }
            else
            {
                Sha256Hex.Require("source", source, member.SourceBytes, member.SourceSha256);

                output = await UniversalPatcher.ApplyPatchAsync(source, ReadDelta(member), null, ct);

                Sha256Hex.Require("result", output, member.TargetBytes, member.TargetSha256);
            }

            await emit(new ExpandedFile($"{OutputRoot}/{SafePath(member.Path)}", output));

            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log($"{titleId} {member.Path}: {ex.Message}", LogLevel.Error);

            onBytes(member.TargetBytes);

            return false;
        }
    }

    private byte[] ReadDelta(CpkMember member)
    {
        string path = member.Delta ?? throw new InvalidDataException("member delta is missing");

        if (!_patches.TryGetValue(path, out var file))
            file = _patches.FirstOrDefault(p => p.Key.EndsWith($"/{path}", StringComparison.OrdinalIgnoreCase)).Value ?? throw new FileNotFoundException(path);

        byte[] data = group.PatchCtx.Accessor.ReadAllBytes(file.Raw);

        if (member.DeltaSha256 is not null && !Sha256Hex.Matches(data, member.DeltaSha256))
            throw new InvalidDataException($"damaged patch: {path}");

        return data;
    }

    private static string SafePath(string path)
    {
        string normalized = PatchShared.NormalizeZipPath(path);

        if (normalized.Length == 0 || normalized.Contains(':') || normalized.Split('/').Any(s => s.Length == 0 || s is "." or ".."))
            throw new InvalidDataException($"unsafe member path: {path}");

        return normalized;
    }

    private static Dictionary<string, PatchContainerFile> BuildPatchMap(MergeGroup group)
    {
        var map = new Dictionary<string, PatchContainerFile>(StringComparer.OrdinalIgnoreCase);

        foreach (var file in group.PatchCtx.Files)
            map.TryAdd(file.Path, file);

        return map;
    }
}