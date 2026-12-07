using System.Buffers.Binary;
using Common.Localization;

namespace N3DS.Core.Services;

public static class NcsdTrimmer
{
    private const byte MediaTypeCard2 = 2;
    private const int BufferSize = 1024 * 1024;

    public static (long trimmedSize, bool isCard2) GetLayout(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        byte[] header = new byte[0x200];

        stream.ReadExactly(header, 0, header.Length);

        if (!header.AsSpan(0x100, 4).SequenceEqual("NCSD"u8))
            throw new InvalidDataException(Loc.S.ErrNcsdMagicMismatch);

        if (header[0x18D] == MediaTypeCard2)
            return (stream.Length, true);

        long blockSize = 1L << (header[0x18E] + 9);
        long trimmedSize = 0;

        for (int i = 0; i < 8; i++)
        {
            int off = 0x120 + i * 8;
            uint partOffset = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(off));
            uint partSize = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(off + 4));

            if (partOffset == 0 || partSize == 0)
                continue;

            trimmedSize = Math.Max(trimmedSize, ((long)partOffset + partSize) * blockSize);
        }

        if (trimmedSize == 0)
            throw new InvalidDataException(Loc.S.ErrNcsdMagicMismatch);

        return (trimmedSize, false);
    }

    public static async Task TrimAsync(string inputPath, string outputPath, long trimmedSize, Action<long, long>? progress = null, CancellationToken ct = default)
    {
        await using var input = new FileStream(inputPath, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, useAsync: true);
        await using var output = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None, BufferSize, useAsync: true);
        byte[] buffer = new byte[BufferSize];
        long remaining = trimmedSize;
        long written = 0;

        while (remaining > 0)
        {
            ct.ThrowIfCancellationRequested();

            int read = await input.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, remaining)), ct);

            if (read == 0)
                throw new EndOfStreamException();

            await output.WriteAsync(buffer.AsMemory(0, read), ct);

            written += read;
            remaining -= read;

            progress?.Invoke(written, trimmedSize);
        }
    }
}
