using LibHac;
using LibHac.Fs;
using LibHac.Ncm;
using LibHac.Tools.FsSystem.NcaUtils;
using System.Security.Cryptography;
using System.Text;
using Cnmt = LibHac.Tools.Ncm.Cnmt;
using ContentType = LibHac.Ncm.ContentType;

namespace NSW.Core.Services;

public static class CnmtXmlBuilder
{
    private const int HashBufferSize = 81920;

    public static string Build(Cnmt cnmt, Nca metaNca, string metaNcaId, IReadOnlyDictionary<string, Nca> ncas)
    {
        var sb = new StringBuilder();

        sb.AppendLine("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
        sb.AppendLine("<ContentMeta>");

        AppendValue(sb, "Type", cnmt.Type);
        AppendValue(sb, "Id", Id(cnmt.TitleId));
        AppendValue(sb, "Version", cnmt.TitleVersion.Version);

        foreach (var entry in cnmt.ContentEntries)
        {
            string id = Hex(entry.NcaId);
            int? keyGeneration = ncas.TryGetValue(id, out var nca) ? nca.Header.KeyGeneration : null;

            AppendContent(sb, entry.Type, id, entry.Size, Hex(entry.Hash), keyGeneration);
        }

        var (metaSize, metaHash) = HashNca(metaNca);

        AppendContent(sb, ContentType.Meta, metaNcaId, metaSize, metaHash, metaNca.Header.KeyGeneration);
        AppendValue(sb, "Digest", Hex(cnmt.Hash));

        switch (cnmt.Type)
        {
            case ContentMetaType.Application:
                AppendValue(sb, "RequiredSystemVersion", cnmt.MinimumSystemVersion.Version);
                AppendValue(sb, "PatchId", Id(cnmt.PatchTitleId));
                break;
            case ContentMetaType.Patch:
                AppendValue(sb, "RequiredSystemVersion", cnmt.MinimumSystemVersion.Version);
                AppendValue(sb, "ApplicationId", Id(cnmt.ApplicationTitleId));
                break;
            case ContentMetaType.AddOnContent:
                AppendValue(sb, "RequiredApplicationVersion", cnmt.MinimumApplicationVersion.Version);
                AppendValue(sb, "ApplicationId", Id(cnmt.ApplicationTitleId));
                break;
        }

        sb.AppendLine("</ContentMeta>");

        return sb.ToString();
    }

    private static void AppendContent(StringBuilder sb, ContentType type, string id, long size, string hash, int? keyGeneration)
    {
        sb.AppendLine("  <Content>");
        sb.AppendLine($"    <Type>{type}</Type>");
        sb.AppendLine($"    <Id>{id}</Id>");
        sb.AppendLine($"    <Size>{size}</Size>");
        sb.AppendLine($"    <Hash>{hash}</Hash>");

        if (keyGeneration is not null)
            sb.AppendLine($"    <KeyGeneration>{keyGeneration}</KeyGeneration>");

        sb.AppendLine("  </Content>");
    }

    private static void AppendValue(StringBuilder sb, string name, object value) => sb.AppendLine($"  <{name}>{value}</{name}>");

    private static (long Size, string Hash) HashNca(Nca nca)
    {
        var storage = nca.BaseStorage;

        storage.GetSize(out long size).ThrowIfFailure();

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        byte[] buffer = new byte[HashBufferSize];

        for (long offset = 0; offset < size; offset += buffer.Length)
        {
            int count = (int)Math.Min(buffer.Length, size - offset);

            storage.Read(offset, buffer.AsSpan(0, count)).ThrowIfFailure();
            hash.AppendData(buffer, 0, count);
        }

        return (size, Hex(hash.GetHashAndReset()));
    }

    private static string Id(ulong id) => $"0x{id:x16}";

    private static string Hex(byte[] bytes) => Convert.ToHexString(bytes).ToLowerInvariant();
}
