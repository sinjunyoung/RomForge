using Common.Models;
using N3DS.Core.Interfaces;
using N3DS.Core.Models;
using System.Buffers.Binary;

namespace N3DS.Core.Services;

public class RepackedNcsdSource : INcsdSource
{
    private readonly Dictionary<int, (NcchUnpackResult unpack, byte[] exefsBlock, Stream ncchSource, RomFsUnpackResult? romFs, IRomFsFileSource? patchSource, long ncchSize)> _ncchs;

    private RepackedNcsdSource(Dictionary<int, (NcchUnpackResult unpack, byte[] exefsBlock, Stream ncchSource, RomFsUnpackResult? romFs, IRomFsFileSource? patchSource, long ncchSize)> ncchs, IReadOnlyList<Contents> contents, NcsdCardInfo cardInfo)
    {
        _ncchs = ncchs;
        Contents = contents;
        CardInfo = cardInfo;
    }

    public static async Task<RepackedNcsdSource> CreateAsync(Dictionary<int, (NcchUnpackResult unpack, byte[] exefsBlock, Stream ncchSource, RomFsUnpackResult? romFs, IRomFsFileSource? patchSource)> ncchs, IReadOnlyList<Contents> contents, Action<string, LogLevel>? log = null, NcsdCardInfo? cardInfo = null, CancellationToken ct = default)
    {
        if (cardInfo is null)
        {
            byte[]? exHeader = ncchs.TryGetValue(0, out var part0) ? part0.unpack.ExHeader : null;

            cardInfo = NcsdCardInfo.FromSaveSize(exHeader is { Length: >= 0x1C4 } ? BinaryPrimitives.ReadUInt32LittleEndian(exHeader.AsSpan(0x1C0)) : 0);
        }

        var resolved = new Dictionary<int, (NcchUnpackResult, byte[], Stream, RomFsUnpackResult?, IRomFsFileSource?, long)>();
        var updatedContents = new List<Contents>();

        foreach (var chunk in contents)
        {
            if (ncchs.TryGetValue(chunk.ContentIndex, out var entry))
            {
                var (unpack, exefsBlock, ncchSource, romFs, patchSource) = entry;
                long size = await NcchBuilder.CalculateSizeAsync(unpack, exefsBlock, romFs, patchSource, ncchSource, log, ct);

                resolved[chunk.ContentIndex] = (unpack, exefsBlock, ncchSource, romFs, patchSource, size);
                updatedContents.Add(new Contents
                {
                    ContentId = chunk.ContentId,
                    ContentIndex = chunk.ContentIndex,
                    ContentSize = size,
                    ContentType = chunk.ContentType,
                });
            }
            else
                updatedContents.Add(chunk);
        }

        return new RepackedNcsdSource(resolved, updatedContents, cardInfo);
    }

    public IReadOnlyList<Contents> Contents { get; }

    public NcsdCardInfo? CardInfo { get; }

    public Action<string, LogLevel>? Log { get; init; }

    public async ValueTask<(Stream ncchStream, long ncchSize)> OpenContentDecrypted(int contentIndex)
    {
        var (unpack, exefsBlock, ncchSource, romFs, patchSource, ncchSize) = _ncchs[contentIndex];
        var output = new MemoryStream();

        await NcchBuilder.BuildAsync(unpack, exefsBlock, ncchSource, romFs, output);

        output.Position = 0;

        return (output, ncchSize);
    }

    public async Task WriteContentAsync(int contentIndex, Stream output, long totalBytes, Action<long, long>? progress = null, CancellationToken ct = default)
    {
        var (unpack, exefsBlock, ncchSource, romFs, patchSource, ncchSize) = _ncchs[contentIndex];

        long basePos = output.Position;

        await NcchBuilder.BuildAsync(unpack, exefsBlock, ncchSource, romFs, output, patchSource, progress, Log, ct);

        output.Position = basePos + ncchSize;
    }

    public ValueTask<NcchHeader> GetNcchHeaderAsync(int contentIndex, CancellationToken ct = default)
    {
        var (unpack, _, _, _, _, _) = _ncchs[contentIndex];
        return ValueTask.FromResult(unpack.Header);
    }

    public ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        return ValueTask.CompletedTask;
    }
}