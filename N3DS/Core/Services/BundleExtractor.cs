using Common.Models;
using N3DS.Core.IO;
using System.Text;

namespace N3DS.Core.Services;

public sealed record BundleEntry(string Name, long Offset, long Size);

public static class BundleExtractor
{
    private const int MaxEntries = 1024;

    public static async Task<List<BundleEntry>> ReadEntriesAsync(string path, CancellationToken ct = default)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.Asynchronous);

        var entries = new List<BundleEntry>();
        byte[] header = new byte[BundleFormat.BlockSize];
        long position = 0;

        while (position + BundleFormat.BlockSize <= stream.Length)
        {
            stream.Position = position;

            await stream.ReadExactlyAsync(header, ct);

            if (header.All(b => b == 0))
                break;

            if (!VerifyChecksum(header))
                throw new InvalidDataException(path);

            string name = ReadName(header);
            long size = ReadOctal(header, 124, 12);
            long dataOffset = position + BundleFormat.BlockSize;

            if (size < 0 || dataOffset + size > stream.Length)
                throw new InvalidDataException(path);

            char type = (char)header[156];

            if ((type == '0' || type == '\0') && name.Length > 0 && !name.StartsWith('.'))
                entries.Add(new BundleEntry(name, dataOffset, size));

            if (entries.Count > MaxEntries)
                throw new InvalidDataException(path);

            position = dataOffset + (size + BundleFormat.BlockSize - 1) / BundleFormat.BlockSize * BundleFormat.BlockSize;
        }

        if (entries.Count == 0)
            throw new InvalidDataException(path);

        return entries;
    }

    public static async Task<BundleEntry> FindMainEntryAsync(string path, CancellationToken ct = default)
    {
        var entries = await ReadEntriesAsync(path, ct);

        return entries.FirstOrDefault(e => BundleFormat.IsSourceExtension(e.Name)) ?? throw new InvalidDataException(path);
    }

    public static Stream OpenEntry(string bundlePath, BundleEntry entry) => new BundleEntryStream(File.Open(bundlePath, FileMode.Open, FileAccess.Read, FileShare.Read), entry.Offset, entry.Size);

    public static async Task<string> ExtractAsync(string bundlePath, string outputFolder, IProgress<ProgressInfo>? progress = null, Action<string, LogLevel>? log = null, CancellationToken ct = default)
    {
        var entries = (await ReadEntriesAsync(bundlePath, ct)).Where(e => e.Name != BundleFormat.MetadataEntryName).ToList();
        long total = entries.Sum(e => e.Size);
        long done = 0;
        int lastPercent = -1;
        bool completed = false;

        Directory.CreateDirectory(outputFolder);

        try
        {
            await using var stream = new FileStream(bundlePath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.Asynchronous);

            byte[] buffer = new byte[1 << 20];

            foreach (var entry in entries)
            {
                ct.ThrowIfCancellationRequested();

                string fileName = BundleFormat.Sanitize(entry.Name);

                if (fileName.Length == 0)
                    continue;

                string target = Common.Services.Utils.GetUniqueFilePath(Path.Combine(outputFolder, fileName));

                log?.Invoke(Path.GetFileName(target), LogLevel.Info);

                stream.Position = entry.Offset;

                await using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16, true);

                long remaining = entry.Size;

                while (remaining > 0)
                {
                    int read = await stream.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, remaining)), ct);

                    if (read == 0)
                        throw new EndOfStreamException(entry.Name);

                    await output.WriteAsync(buffer.AsMemory(0, read), ct);

                    remaining -= read;
                    done += read;

                    int percent = total == 0 ? 100 : (int)(done * 100 / total);

                    if (percent != lastPercent)
                    {
                        lastPercent = percent;
                        progress?.Report(new ProgressInfo(percent, Path.GetFileName(target), string.Empty, string.Empty, string.Empty));
                    }
                }
            }

            completed = true;
        }
        finally
        {
            if (!completed)
            {
                try
                {
                    Directory.Delete(outputFolder, true);
                }
                catch { }
            }
        }

        return outputFolder;
    }

    private static string ReadName(byte[] header)
    {
        int length = Array.IndexOf(header, (byte)0, 0, 100);

        if (length < 0)
            length = 100;

        return Encoding.UTF8.GetString(header, 0, length);
    }

    private static long ReadOctal(byte[] header, int offset, int length)
    {
        string text = Encoding.ASCII.GetString(header, offset, length).Trim('\0', ' ');

        return text.Length == 0 ? 0 : Convert.ToInt64(text, 8);
    }

    private static bool VerifyChecksum(byte[] header)
    {
        long expected;

        try
        {
            expected = ReadOctal(header, 148, 8);
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException)
        {
            return false;
        }

        long sum = 0;

        for (int i = 0; i < header.Length; i++)
            sum += i is >= 148 and < 156 ? (byte)' ' : header[i];

        return sum == expected;
    }
}
