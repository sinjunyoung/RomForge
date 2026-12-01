using Common.Models;
using Common.Services;
using System.Buffers;
using System.Text;
using WiiGC.Core.Interfaces;
using WiiGC.Core.Models.Wii;

namespace WiiGC.Core.Services.Wii;

public sealed class WiiBrowserSession : IBrowserSession
{
    private const int BufferSize = 1024 * 1024;

    private readonly IRvzInputSource _input;
    private readonly PartitionReader _reader;
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    private sealed record Entry(byte[]? Data, long Offset, long Size);

    public string? RootName { get; }

    public IReadOnlyList<BrowserFile> Files { get; }

    private WiiBrowserSession(IRvzInputSource input, PartitionReader reader, WiiDiscLayout layout)
    {
        _input = input;
        _reader = reader;

        RootName = Encoding.ASCII.GetString(layout.Boot, 0, 6);

        var files = new List<BrowserFile>();

        void AddData(string folder, string name, byte[] data)
        {
            string path = $"{folder}/{name}";

            _entries[path] = new Entry(data, 0, data.Length);
            files.Add(new BrowserFile(path, data.Length, data.Length, false));
        }

        void AddRange(string path, long offset, long size)
        {
            _entries[path] = new Entry(null, offset, size);
            files.Add(new BrowserFile(path, size, size, false));
        }

        AddData(FolderLayout.Sys, FolderLayout.Boot, layout.Boot);
        AddData(FolderLayout.Sys, FolderLayout.Bi2, layout.Bi2);
        AddData(FolderLayout.Sys, FolderLayout.Apploader, layout.Apploader);
        AddRange($"{FolderLayout.Sys}/{FolderLayout.Dol}", layout.DolOffset, layout.DolSize);
        AddData(FolderLayout.Meta, FolderLayout.Disc, layout.Disc);
        AddData(FolderLayout.Meta, FolderLayout.Partition, layout.Partition);
        AddData(FolderLayout.Meta, FolderLayout.Tmd, layout.Tmd);
        AddData(FolderLayout.Meta, FolderLayout.Cert, layout.Cert);

        foreach (var file in layout.Files)
            AddRange($"{FolderLayout.Files}/{file.Path.TrimStart('/')}", file.Offset, file.Size);

        files.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Path, b.Path));

        Files = files;
    }

    public static WiiBrowserSession Open(string path)
    {
        var input = RvzInputSource.Open(path);
        PartitionReader? reader = null;

        try
        {
            var target = WiiDiscLayout.FindTarget(input);

            reader = new PartitionReader(input, target);

            var layout = WiiDiscLayout.Read(input, reader, target);

            return new WiiBrowserSession(input, reader, layout);
        }
        catch
        {
            reader?.Dispose();
            input.Dispose();

            throw;
        }
    }

    public void Save(BrowserFile file, Stream destination, bool decrypted, Action<long>? onProgress)
    {
        var entry = _entries[file.Path];

        if (entry.Data is not null)
        {
            destination.Write(entry.Data);

            onProgress?.Invoke(entry.Data.Length);

            return;
        }

        var pool = ArrayPool<byte>.Shared;
        byte[] buffer = pool.Rent(BufferSize);

        try
        {
            long offset = entry.Offset;
            long remaining = entry.Size;

            while (remaining > 0)
            {
                int count = (int)Math.Min(buffer.Length, remaining);

                _reader.Read(offset, buffer.AsSpan(0, count));

                destination.Write(buffer, 0, count);

                offset += count;
                remaining -= count;

                onProgress?.Invoke(count);
            }
        }
        finally
        {
            pool.Return(buffer);
        }
    }

    public void Dispose()
    {
        _reader.Dispose();
        _input.Dispose();
    }
}
