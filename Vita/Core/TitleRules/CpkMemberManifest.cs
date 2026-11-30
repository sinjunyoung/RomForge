using System.Text.Json;
using Vita.Core.Models;

namespace Vita.Core.TitleRules;

internal sealed record CpkArchive(string Path, long Bytes, string Sha256);

internal sealed record CpkMember(string Path, int Archive, long Offset, long SourceBytes, string SourceSha256, long TargetBytes, string TargetSha256, string? Delta, string? DeltaSha256);

internal sealed class CpkMemberManifest
{
    public required string TitleId { get; init; }

    public required IReadOnlyList<CpkArchive> Archives { get; init; }

    public required IReadOnlyList<CpkMember> Members { get; init; }

    public static CpkMemberManifest? Find(MergeGroup group, string titleId)
    {
        var file = group.PatchCtx.Files.FirstOrDefault(f => f.Path.Equals("manifest.json", StringComparison.OrdinalIgnoreCase) || f.Path.EndsWith("/manifest.json", StringComparison.OrdinalIgnoreCase));

        if (file is null)
            return null;

        var manifest = Parse(group.PatchCtx.Accessor.ReadAllBytes(file.Raw));

        return manifest.TitleId.Equals(titleId, StringComparison.OrdinalIgnoreCase) ? manifest : null;
    }

    private static CpkMemberManifest Parse(byte[] json)
    {
        ReadOnlySpan<byte> bom = [0xEF, 0xBB, 0xBF];

        var utf8 = json.AsMemory();

        if (utf8.Span.StartsWith(bom))
            utf8 = utf8[bom.Length..];

        using var document = JsonDocument.Parse(utf8);
        var root = document.RootElement;

        if (root.GetProperty("schema").GetInt32() != 1)
            throw new InvalidDataException("unsupported manifest schema");

        var archives = root.GetProperty("archives").EnumerateArray()
            .Select(a => new CpkArchive(a.GetProperty("path").GetString() ?? string.Empty, a.GetProperty("bytes").GetInt64(), a.GetProperty("sha256").GetString() ?? string.Empty))
            .ToList();

        var members = root.GetProperty("files").EnumerateArray()
            .Select(f => new CpkMember(
                f.GetProperty("path").GetString() ?? string.Empty,
                f.GetProperty("archive").GetInt32(),
                f.GetProperty("offset").GetInt64(),
                f.GetProperty("source_bytes").GetInt64(),
                f.GetProperty("source_sha256").GetString() ?? string.Empty,
                f.GetProperty("target_bytes").GetInt64(),
                f.GetProperty("target_sha256").GetString() ?? string.Empty,
                f.TryGetProperty("delta", out var delta) ? delta.GetString() : null,
                f.TryGetProperty("delta_sha256", out var deltaSha) ? deltaSha.GetString() : null))
            .ToList();

        if (members.Any(m => m.Archive < 0 || m.Archive >= archives.Count))
            throw new InvalidDataException("invalid archive index in manifest");

        return new CpkMemberManifest
        {
            TitleId = root.GetProperty("title_id").GetString() ?? string.Empty,
            Archives = archives,
            Members = members
        };
    }
}