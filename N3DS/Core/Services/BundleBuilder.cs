using Common.Models;
using System.Text;

namespace N3DS.Core.Services;

public sealed record BundleSource(string Path, string TitleId, string? Title);

public static class BundleBuilder
{
    public static async Task<string> BuildAsync(string outputPath, IReadOnlyList<BundleSource> sources, IProgress<ProgressInfo>? progress = null, Action<string, LogLevel>? log = null, CancellationToken ct = default)
    {
        if (sources.Count == 0 || sources.Count > BundleFormat.MaxSourceCount)
            throw new InvalidOperationException(nameof(sources));

        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var names = new List<string>();
        long total = 0;

        for (int i = 0; i < sources.Count; i++)
        {
            string ext = Path.GetExtension(sources[i].Path).ToLowerInvariant();

            if (i > 0 && ext != ".cia")
                throw new InvalidOperationException(sources[i].Path);

            names.Add(BundleFormat.BuildEntryName(sources[i].TitleId, sources[i].Title, ext, used));
            total += new FileInfo(sources[i].Path).Length;
        }

        byte[] metadata = BundleFormat.BuildMetadata(names[0], DateTime.UtcNow);

        total += metadata.Length;

        bool completed = false;

        try
        {
            await using (var output = new FileStream(outputPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16, true))
            {
                long done = 0;
                int lastPercent = -1;

                void Report(string label, string titleId, long add)
                {
                    done += add;

                    int percent = total == 0 ? 100 : (int)(done * 100 / total);

                    if (percent == lastPercent)
                        return;

                    lastPercent = percent;
                    progress?.Report(new ProgressInfo(percent, label, titleId, string.Empty, string.Empty));
                }

                await WriteEntryAsync(output, BundleFormat.MetadataEntryName, new MemoryStream(metadata), metadata.Length, add => Report(BundleFormat.MetadataEntryName, string.Empty, add), ct);

                for (int i = 0; i < sources.Count; i++)
                {
                    ct.ThrowIfCancellationRequested();

                    log?.Invoke(names[i], LogLevel.Info);

                    await using var input = new FileStream(sources[i].Path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.Asynchronous | FileOptions.SequentialScan);

                    string label = names[i];
                    string titleId = sources[i].TitleId;

                    await WriteEntryAsync(output, label, input, input.Length, add => Report(label, titleId, add), ct);
                }

                await output.WriteAsync(new byte[BundleFormat.BlockSize * 2], ct);
                await output.FlushAsync(ct);
            }

            completed = true;
        }
        finally
        {
            if (!completed && File.Exists(outputPath))
            {
                try
                {
                    File.Delete(outputPath);
                }
                catch { }
            }
        }

        return outputPath;
    }

    private static async Task WriteEntryAsync(Stream output, string name, Stream input, long size, Action<long> onWritten, CancellationToken ct)
    {
        await output.WriteAsync(CreateHeader(name, size), ct);

        byte[] buffer = new byte[1 << 20];
        long remaining = size;

        while (remaining > 0)
        {
            int read = await input.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, remaining)), ct);

            if (read == 0)
                throw new EndOfStreamException(name);

            await output.WriteAsync(buffer.AsMemory(0, read), ct);

            remaining -= read;
            onWritten(read);
        }

        int padding = (int)((BundleFormat.BlockSize - size % BundleFormat.BlockSize) % BundleFormat.BlockSize);

        if (padding > 0)
            await output.WriteAsync(new byte[padding], ct);
    }

    private static byte[] CreateHeader(string name, long size)
    {
        byte[] header = new byte[BundleFormat.BlockSize];
        byte[] nameBytes = Encoding.UTF8.GetBytes(name);

        if (nameBytes.Length > 100)
            throw new InvalidOperationException(name);

        nameBytes.CopyTo(header, 0);

        WriteOctal(header, 100, 8, 0x1A4);
        WriteOctal(header, 108, 8, 0);
        WriteOctal(header, 116, 8, 0);
        WriteOctal(header, 124, 12, size);
        WriteOctal(header, 136, 12, DateTimeOffset.UtcNow.ToUnixTimeSeconds());

        Array.Fill(header, (byte)' ', 148, 8);

        header[156] = (byte)'0';

        Encoding.ASCII.GetBytes("ustar").CopyTo(header, 257);
        Encoding.ASCII.GetBytes("00").CopyTo(header, 263);

        long checksum = 0;

        foreach (byte b in header)
            checksum += b;

        WriteOctal(header, 148, 7, checksum);

        header[155] = (byte)' ';

        return header;
    }

    private static void WriteOctal(byte[] buffer, int offset, int length, long value)
    {
        string text = Convert.ToString(value, 8).PadLeft(length - 1, '0');

        if (text.Length > length - 1)
            throw new InvalidOperationException(value.ToString());

        Encoding.ASCII.GetBytes(text).CopyTo(buffer, offset);

        buffer[offset + length - 1] = 0;
    }
}
