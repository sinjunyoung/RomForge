using Common.Localization;
using CHD.Core.Models;
using CHD.Core.Services;
using Common.Models;
using Common.Services;
using K4os.Compression.LZ4;
using LibDeflate;
using PSP.Core.Models;
using System.Buffers.Binary;
using System.Diagnostics;

namespace PSP.Core.Services;

public class CsoService
{
    private const uint HeaderSize = 0x18;
    private const int IoBufferSize = 1 << 20;

    private readonly ChdmanService _chdman = new();

    public static Task DecompressAsync(Stream input, Stream output, IProgress<ProgressInfo>? progress = null, CancellationToken ct = default) =>
        Task.Run(() =>
        {
            using var reader = CsoReader.Open(input, true);
            var bout = new BufferedStream(output, IoBufferSize);
            var block = new byte[reader.BlockSize];
            int blockCount = reader.BlockCount;
            var reporter = progress is null ? null : new ProgressReporter(Loc.S.StatusUnzipping, string.Empty, blockCount, progress);
            var report = reporter?.CreateAction();

            for (int i = 0; i < blockCount; i++)
            {
                ct.ThrowIfCancellationRequested();

                int length = reader.ReadBlock(i, block);

                bout.Write(block.AsSpan(0, length));

                report?.Invoke(i + 1, blockCount);
            }

            bout.Flush();
        }, ct);

    public static Task CompressAsync(Stream input, Stream output, byte[]? magic = null, byte version = 1, bool isLz4 = false, IProgress<ProgressInfo>? progress = null, CancellationToken ct = default) =>
        Task.Run(() =>
        {
            magic ??= CsoHeader.MagicCSO;
            isLz4 = isLz4 || version == 2;

            var bin = new BufferedStream(input, IoBufferSize);
            var bout = new BufferedStream(output, IoBufferSize);

            bout.Write(magic);

            const uint blockSize = 2048;
            long totalSize = input.Length;
            int blockCount = (int)Math.Ceiling((double)totalSize / blockSize);
            byte indexShift = ComputeIndexShift(totalSize + (blockCount + 1) * 4L, blockCount);
            uint align = 1u << indexShift;
            var headerBytes = new byte[HeaderSize - 4];

            BinaryPrimitives.WriteUInt32LittleEndian(headerBytes.AsSpan()[0..], HeaderSize);
            BinaryPrimitives.WriteUInt64LittleEndian(headerBytes.AsSpan()[4..], (ulong)totalSize);
            BinaryPrimitives.WriteUInt32LittleEndian(headerBytes.AsSpan()[12..], blockSize);

            headerBytes[16] = version;
            headerBytes[17] = indexShift;

            bout.Write(headerBytes);

            long indexOffset = bout.Position;
            var indexTable = new uint[blockCount + 1];

            bout.Write(new byte[(blockCount + 1) * 4]);
            AlignPad(bout, align);

            var inputBuf = new byte[blockSize];
            var compBuf = new byte[blockSize * 2];
            var reporter = progress is null ? null : new ProgressReporter(Loc.S.LogStatusCompressing, string.Empty, blockCount, progress);
            var report = reporter?.CreateAction();
            using var compressor = isLz4 ? null : new DeflateCompressor(1);

            for (int i = 0; i < blockCount; i++)
            {
                ct.ThrowIfCancellationRequested();

                int read = bin.ReadAtLeast(inputBuf, (int)Math.Min(blockSize, totalSize - (long)i * blockSize), throwOnEndOfStream: false);
                long blockOffset = bout.Position;
                long shiftedOffset = blockOffset >> indexShift;

                if (shiftedOffset > 0x7FFFFFFFL)
                    throw new InvalidOperationException(Loc.S.ErrIndexShiftBlockOffsetOverflow(i, blockOffset));

                indexTable[i] = (uint)shiftedOffset;

                int compLen;
                bool useUncompressed;

                if (isLz4)
                {
                    compLen = LZ4Codec.Encode(inputBuf, 0, read, compBuf, 0, compBuf.Length);
                    useUncompressed = compLen <= 0 || compLen >= read;
                }
                else
                {
                    compLen = compressor!.Compress(inputBuf.AsSpan(0, read), compBuf);
                    useUncompressed = compLen <= 0 || compLen >= read;
                }

                if (useUncompressed)
                {
                    indexTable[i] |= 0x80000000u;
                    bout.Write(inputBuf.AsSpan(0, read));
                }
                else
                    bout.Write(compBuf.AsSpan(0, compLen));

                AlignPad(bout, align);

                report?.Invoke(i + 1, blockCount);
            }

            {
                long finalShifted = bout.Position >> indexShift;

                if (finalShifted > 0x7FFFFFFFL)
                    throw new InvalidOperationException(Loc.S.ErrIndexShiftFinalOffsetOverflow(bout.Position));

                indexTable[blockCount] = (uint)finalShifted;
            }

            bout.Seek(indexOffset, SeekOrigin.Begin);

            var indexBytes = new byte[(blockCount + 1) * 4];

            for (int i = 0; i <= blockCount; i++)
                BinaryPrimitives.WriteUInt32LittleEndian(indexBytes.AsSpan(i * 4), indexTable[i]);

            bout.Write(indexBytes);
            bout.Flush();
        }, ct);

    public static Task TranscodeAsync(Stream input, Stream output, byte[]? targetMagic = null, bool targetIsLz4 = false, byte targetVersion = 1, IProgress<ProgressInfo>? progress = null, CancellationToken ct = default) =>
        Task.Run(() =>
        {
            using var reader = CsoReader.Open(input, true);
            var bout = new BufferedStream(output, IoBufferSize);
            var header = reader.Header;
            int blockCount = reader.BlockCount;

            targetMagic ??= CsoHeader.MagicCSO;
            targetIsLz4 = targetIsLz4 || targetVersion == 2;

            byte dstIndexShift = ComputeIndexShift((long)header.UncompressedSize + (blockCount + 1) * 4L, blockCount);
            uint dstAlign = 1u << dstIndexShift;

            bout.Write(targetMagic);

            var dstHeaderBytes = new byte[HeaderSize - 4];

            BinaryPrimitives.WriteUInt32LittleEndian(dstHeaderBytes.AsSpan()[0..], HeaderSize);
            BinaryPrimitives.WriteUInt64LittleEndian(dstHeaderBytes.AsSpan()[4..], header.UncompressedSize);
            BinaryPrimitives.WriteUInt32LittleEndian(dstHeaderBytes.AsSpan()[12..], header.BlockSize);

            dstHeaderBytes[16] = targetVersion;
            dstHeaderBytes[17] = dstIndexShift;

            bout.Write(dstHeaderBytes);

            long dstIndexOffset = bout.Position;
            var dstIndex = new uint[blockCount + 1];

            bout.Write(new byte[(blockCount + 1) * 4]);

            AlignPad(bout, dstAlign);

            var rawBuf = new byte[header.BlockSize];
            var compBuf = new byte[header.BlockSize * 2];
            var reporter = progress is null ? null : new ProgressReporter(Loc.S.StatusConverting, string.Empty, blockCount, progress);
            var report = reporter?.CreateAction();
            using var deflateCompressor = targetIsLz4 ? null : new DeflateCompressor(1);

            for (int i = 0; i < blockCount; i++)
            {
                ct.ThrowIfCancellationRequested();

                int rawLen = reader.ReadBlock(i, rawBuf);

                long dstBlockOffset = bout.Position;
                long dstShiftedOffset = dstBlockOffset >> dstIndexShift;

                if (dstShiftedOffset > 0x7FFFFFFFL)
                    throw new InvalidOperationException(Loc.S.ErrIndexShiftBlockOffsetOverflow(i, dstBlockOffset));

                dstIndex[i] = (uint)dstShiftedOffset;

                int compLen;
                bool dstUncompressed;

                if (targetIsLz4)
                {
                    compLen = LZ4Codec.Encode(rawBuf, 0, rawLen, compBuf, 0, compBuf.Length);
                    dstUncompressed = compLen <= 0 || compLen >= rawLen;
                }
                else
                {
                    compLen = deflateCompressor!.Compress(rawBuf.AsSpan(0, rawLen), compBuf);
                    dstUncompressed = compLen <= 0 || compLen >= rawLen;
                }

                if (dstUncompressed)
                {
                    dstIndex[i] |= 0x80000000u;
                    bout.Write(rawBuf.AsSpan(0, rawLen));
                }
                else
                    bout.Write(compBuf.AsSpan(0, compLen));

                AlignPad(bout, dstAlign);

                report?.Invoke(i + 1, blockCount);
            }

            long finalShifted = bout.Position >> dstIndexShift;

            if (finalShifted > 0x7FFFFFFFL)
                throw new InvalidOperationException(Loc.S.ErrIndexShiftFinalOffsetOverflow(bout.Position));

            dstIndex[blockCount] = (uint)finalShifted;

            bout.Seek(dstIndexOffset, SeekOrigin.Begin);

            var dstIndexBytes = new byte[(blockCount + 1) * 4];

            for (int i = 0; i <= blockCount; i++)
                BinaryPrimitives.WriteUInt32LittleEndian(dstIndexBytes.AsSpan(i * 4), dstIndex[i]);

            bout.Write(dstIndexBytes);
            bout.Flush();
        }, ct);

    private static byte ComputeIndexShift(long baseSize, int blockCount)
    {
        byte shift = 0;

        while (shift < 31)
        {
            long align = 1L << shift;
            long worstCaseSize = baseSize + (long)blockCount * (align - 1) + 4096;

            if (worstCaseSize < (0x80000000L << shift))
                break;

            shift++;
        }

        return shift;
    }

    private static void AlignPad(Stream stream, uint align)
    {
        if (align <= 1)
            return;

        long rem = stream.Position % align;

        if (rem != 0)
            stream.Write(new byte[align - rem]);
    }

    public static async Task CompressFromChdAsync(string chdPath, Stream output, byte[]? magic = null, byte version = 1, bool isLz4 = false, IProgress<ProgressInfo>? progress = null, CancellationToken ct = default)
    {
        var info = ChdInfoReader.ReadChdInfo(chdPath);
        using var chdStream = ChdIsoStreamFactory.TryOpen(chdPath, info) ?? throw new NotSupportedException(Loc.S.ErrChdNotConvertibleToCso(info.SourceType, info.TrackCount, info.Tracks?.FirstOrDefault()?.TrackType ?? Loc.S.LabelUnknown));

        await CompressAsync(chdStream, output, magic: magic, version: version, isLz4: isLz4, progress: progress, ct: ct);
    }

    public async Task<bool> CompressToChdAsync(string isoPath, string chdPath, string compression = "zlib", IProgress<ProgressInfo>? progress = null, CancellationToken ct = default)
    {
        var rawSectorMode = CdRawSectorDetector.Detect(isoPath);
        bool success = rawSectorMode != CdRawSectorMode.None ? await _chdman.CreateCdAsync(isoPath, chdPath, string.Empty, progress, ct) : await _chdman.CreateDvdAsync(isoPath, chdPath, compression, progress, ct);

        if (!success || !File.Exists(chdPath))
            throw new InvalidOperationException(Loc.S.ErrChdCreateFailed);

        return true;
    }

    public async Task<bool> CompressCsoToChdAsync(string csoPath, string chdPath, IProgress<ProgressInfo>? progress = null, string compression = "zlib", CancellationToken ct = default)
    {
        var tmpIso = Utils.GetUniqueFilePath(Path.ChangeExtension(csoPath, ".iso"));

        try
        {
            await using (var csoStream = File.OpenRead(csoPath))
            await using (var isoStream = File.Create(tmpIso))
            {
                await DecompressAsync(csoStream, isoStream, progress, ct);
                await isoStream.FlushAsync(ct);
            }

            bool success = await _chdman.CreateDvdAsync(tmpIso, chdPath, compression, progress, ct);

            if (!success || !File.Exists(chdPath))
                throw new InvalidOperationException(Loc.S.ErrChdCreateFailed);

            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex.Message);
            throw;
        }
        finally
        {
            File.Delete(tmpIso);
        }
    }

    public async Task ExtractChdToIsoAsync(string chdPath, string isoPath, IProgress<ProgressInfo>? progress = null, CancellationToken ct = default)
    {
        var info = ChdInfoReader.ReadChdInfo(chdPath);

        if (info.SourceType == ChdSourceType.DVD)
        {
            if (!await _chdman.ExtractRawAsync(chdPath, isoPath, progress, ct) || !File.Exists(isoPath))
                throw new InvalidOperationException(Loc.S.ErrChdExtractFailed);
        }
        else if (info.SourceType == ChdSourceType.ISO)
        {
            using var chdStream = ChdIsoStreamFactory.TryOpen(chdPath, info)!;
            long totalLength = chdStream.Length;
            await using var outputStream = File.Create(isoPath);
            var buffer = new byte[1 << 20];
            long written = 0;
            int read;

            while ((read = chdStream.Read(buffer, 0, buffer.Length)) > 0)
            {
                ct.ThrowIfCancellationRequested();

                await outputStream.WriteAsync(buffer.AsMemory(0, read), ct);

                written += read;

                progress?.Report(new ProgressInfo { Percent = totalLength > 0 ? (int)(written * 100 / totalLength) : 100, Label = Loc.S.ProgressExtractingIso });
            }
        }
        else
        {
            string trackType = info?.Tracks?.FirstOrDefault()?.TrackType ?? Loc.S.LabelUnknown;
            throw new NotSupportedException(Loc.S.ErrChdNotExtractableToIso(info?.SourceType, info?.TrackCount, trackType));
        }
    }
}