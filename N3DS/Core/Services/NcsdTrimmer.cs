using System.Buffers.Binary;
using Common.Localization;

namespace N3DS.Core.Services;

public static class NcsdTrimmer
{
    private const byte MediaTypeCard2 = 2;
    private const int BufferSize = 1024 * 1024;
    private const int WritableRegionOffset = 0x200;

    private static readonly Dictionary<long, long> Card2UnusedSizes = new()
    {
        [512L * 1024 * 1024] = 37224448,
        [1L << 30] = 73924608,
        [2L << 30] = 147324928,
        [4L << 30] = 294649856,
        [8L << 30] = 587202560,
    };

    private readonly record struct Layout(long PartitionsEnd, long WritableStart, long SaveSize, long BlockSize, bool IsCard2)
    {
        public long TrimmedSize => PartitionsEnd + SaveSize;
    }

    public static long GetTrimmedSize(string path) => ReadLayout(path).TrimmedSize;

    public static async Task TrimAsync(string inputPath, string outputPath, Action<long, long>? progress = null, CancellationToken ct = default)
    {
        var layout = ReadLayout(inputPath);
        long total = layout.TrimmedSize;
        long written = 0;
        await using var input = new FileStream(inputPath, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, useAsync: true);
        await using var output = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None, BufferSize, useAsync: true);
        byte[] buffer = new byte[BufferSize];

        void report(long count)
        {
            written += count;

            progress?.Invoke(written, total);
        }

        await CopyRangeAsync(input, output, 0, layout.PartitionsEnd, buffer, report, ct);

        if (!layout.IsCard2)
            return;

        if (layout.SaveSize > 0)
            await CopyRangeAsync(input, output, layout.WritableStart, layout.SaveSize, buffer, report, ct);

        byte[] writableRegion = new byte[4];

        BinaryPrimitives.WriteUInt32LittleEndian(writableRegion, (uint)(layout.PartitionsEnd / layout.BlockSize));

        output.Position = WritableRegionOffset;

        await output.WriteAsync(writableRegion, ct);
    }

    private static Layout ReadLayout(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        byte[] header = new byte[0x300];

        stream.ReadExactly(header, 0, header.Length);

        if (!header.AsSpan(0x100, 4).SequenceEqual("NCSD"u8))
            throw new InvalidDataException(Loc.S.ErrNcsdMagicMismatch);

        long blockSize = 1L << (header[0x18E] + 9);
        long partitionsEnd = 0;

        for (int i = 0; i < 8; i++)
        {
            int off = 0x120 + i * 8;
            uint partOffset = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(off));
            uint partSize = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(off + 4));

            if (partOffset == 0 || partSize == 0)
                continue;

            partitionsEnd = Math.Max(partitionsEnd, ((long)partOffset + partSize) * blockSize);
        }

        if (partitionsEnd == 0)
            throw new InvalidDataException(Loc.S.ErrNcsdMagicMismatch);

        if (header[0x18D] != MediaTypeCard2)
            return new Layout(partitionsEnd, 0, 0, blockSize, false);

        long mediaSize = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(0x104)) * blockSize;
        long writableStart = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(WritableRegionOffset)) * blockSize;
        long available = Math.Max(0, stream.Length - writableStart);
        long saveSize = Card2UnusedSizes.TryGetValue(mediaSize, out long unusedSize) ? mediaSize - unusedSize - writableStart : available;

        return new Layout(partitionsEnd, writableStart, Math.Clamp(saveSize, 0, available), blockSize, true);
    }

    private static async Task CopyRangeAsync(Stream input, Stream output, long start, long length, byte[] buffer, Action<long> onCopied, CancellationToken ct)
    {
        input.Position = start;

        long remaining = length;

        while (remaining > 0)
        {
            ct.ThrowIfCancellationRequested();

            int read = await input.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, remaining)), ct);

            if (read == 0)
                throw new EndOfStreamException();

            await output.WriteAsync(buffer.AsMemory(0, read), ct);

            remaining -= read;

            onCopied(read);
        }
    }
}