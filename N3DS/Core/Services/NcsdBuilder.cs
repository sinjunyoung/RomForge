using N3DS.Core.Interfaces;
using N3DS.Core.Models;
using System.Buffers.Binary;

namespace N3DS.Core.Services;

public class NcsdBuilder
{
    private const int MediaUnit = 0x200;
    private const int NcsdHeadSize = 0x4000;
    private const int FillBufferSize = 1024 * 1024;
    private const byte FillByte = 0xFF;

    public static async Task BuildAsync(INcsdSource ctx, Stream output, Action<long, long>? progress = null, CancellationToken ct = default)
    {
        var partitions = new List<(int index, NcchHeader header, long size)>();
        byte[] hdrBuf = new byte[0x200];

        foreach (var chunk in ctx.Contents.OrderBy(c => c.ContentIndex))
        {
            if (chunk.ContentIndex > 7)
                continue;

            var ncchHeader = await ctx.GetNcchHeaderAsync(chunk.ContentIndex, ct);

            partitions.Add((chunk.ContentIndex, ncchHeader, chunk.ContentSize));
        }

        var card = NcsdCardInfo.From(ctx);

        try
        {
            var partitionMap = new (uint offset, uint size)[8];
            uint currentOffset = NcsdHeadSize / MediaUnit;

            foreach (var (index, _, size) in partitions)
            {
                uint sizeInUnits = (uint)AlignUp(size, MediaUnit) / MediaUnit;

                partitionMap[index] = (currentOffset, sizeInUnits);
                currentOffset += sizeInUnits;
            }

            long partitionsEnd = (long)currentOffset * MediaUnit;
            long saveRegionSize = GetSaveRegionSize(card);
            long mediaSize = NcsdMediaInfo.SelectMediaSize(partitionsEnd + saveRegionSize, card.IsCard2, card.MediaSize);
            byte[] ncsdHeader = BuildNcsdHeader(partitions, partitionMap, (uint)(mediaSize / MediaUnit), card.IsCard2);

            await output.WriteAsync(ncsdHeader, ct);

            byte[] cardInfoHeader = BuildCardInfoHeader(card.IsCard2, partitionsEnd);

            await output.WriteAsync(cardInfoHeader, ct);

            long totalBytes = partitions.Sum(p => p.size);
            long globalWritten = 0;

            foreach (var (index, _, size) in partitions)
            {
                ct.ThrowIfCancellationRequested();

                long aligned = AlignUp(size, MediaUnit);
                Action<long, long>? partitionProgress = progress != null ? (pWritten, _) => progress(globalWritten + pWritten, totalBytes) : null;

                await ctx.WriteContentAsync(index, output, 0, partitionProgress, ct);

                long padding = aligned - size;

                if (padding > 0)
                {
                    byte[] pad = new byte[padding];

                    await output.WriteAsync(pad, ct);
                }

                globalWritten += size;
            }

            if (saveRegionSize > 0)
                await WriteFillAsync(output, saveRegionSize, ct);
        }
        finally { }
    }

    public static long CalculateOutputSize(INcsdSource ctx) => NcsdHeadSize + ctx.Contents
        .Where(c => c.ContentIndex <= 7)
        .Sum(c => AlignUp(c.ContentSize, MediaUnit)) + GetSaveRegionSize(NcsdCardInfo.From(ctx));

    private static long GetSaveRegionSize(NcsdCardInfo card) => card.IsCard2 ? AlignUp(card.SaveSize, MediaUnit) : 0;

    private static async Task WriteFillAsync(Stream output, long length, CancellationToken ct)
    {
        byte[] buffer = new byte[(int)Math.Min(FillBufferSize, length)];

        Array.Fill(buffer, FillByte);

        long remaining = length;

        while (remaining > 0)
        {
            ct.ThrowIfCancellationRequested();

            int count = (int)Math.Min(buffer.Length, remaining);

            await output.WriteAsync(buffer.AsMemory(0, count), ct);

            remaining -= count;
        }
    }

    private static byte[] BuildNcsdHeader(List<(int index, NcchHeader header, long size)> partitions, (uint offset, uint size)[] partitionMap, uint mediaSizeInUnits, bool isCard2)
    {
        byte[] buf = new byte[0x200];

        buf[0x100] = (byte)'N';
        buf[0x101] = (byte)'C';
        buf[0x102] = (byte)'S';
        buf[0x103] = (byte)'D';

        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(0x104), mediaSizeInUnits);

        var part0 = partitions.FirstOrDefault(p => p.index == 0);

        if (part0 != default)
            BinaryPrimitives.WriteUInt64LittleEndian(buf.AsSpan(0x108), part0.header.ProgramId);

        for (int i = 0; i < 8; i++)
        {
            int tableOff = 0x120 + i * 8;

            BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(tableOff), partitionMap[i].offset);
            BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(tableOff + 4), partitionMap[i].size);
        }

        if (part0 != default)
            part0.header.ExtendedHeaderHash.CopyTo(buf, 0x160);

        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(0x180), 0x312);
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(0x184), 0x00);

        buf[0x188 + 4] = 0x01;
        buf[0x188 + 5] = isCard2 ? (byte)0x02 : (byte)0x01;

        foreach (var (index, header, _) in partitions)
        {
            int idOff = 0x190 + index * 8;

            BinaryPrimitives.WriteUInt64LittleEndian(buf.AsSpan(idOff), header.PartitionId);
        }

        return buf;
    }

    private static byte[] BuildCardInfoHeader(bool isCard2, long partitionsEnd)
    {
        byte[] buf = new byte[0x3E00];
        uint writableRegion = isCard2 ? (uint)(partitionsEnd / MediaUnit) : 0xFFFFFFFF;

        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(0x00), writableRegion);
        BinaryPrimitives.WriteUInt64LittleEndian(buf.AsSpan(0x100), (ulong)partitionsEnd);

        return buf;
    }

    private static long AlignUp(long value, long alignment) => (value + alignment - 1) & ~(alignment - 1);
}