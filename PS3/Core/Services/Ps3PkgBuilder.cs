using Common.Localization;
using PS3.Core.IO;
using PS3.Core.Models;
using System.Buffers;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace PS3.Core.Services;

public static class Ps3PkgBuilder
{
    private const uint Magic = 0x7F504B47;
    private const int HeaderSize = 0x80;
    private const int MetadataOffset = 0xC0;
    private const int ShortHashOffset = 3;
    private const int HashLength = 0x10;
    private const int PadLength = 0x30;
    private const int TrailerLength = 0x40;
    private const int TrailerHashOffset = 0x38;
    private const int TrailerHashSource = 12;
    private const int TrailerHashLength = 8;
    private const int EntrySize = 0x20;
    private const int Alignment = 0x10;
    private const int TailLength = 0x60;
    private const int ContentIdOffset = 0x30;
    private const int ContentIdLength = 0x30;
    private const int DigestOffset = 0x60;
    private const int IvOffset = 0x70;
    private const long LicenseeBlock = -1;
    private const uint PackageSizePacket = 4;
    private const int PackageSizeLength = 8;
    private const int PacketHeaderSize = 8;
    private const int CopyChunkSize = 1024 * 1024;

    public static void Build(Ps3PkgManifest manifest, IReadOnlyList<Ps3PkgBuildItem> items, string outputPath, Action<long>? onProgress, CancellationToken ct)
    {
        if (!manifest.IsBuildable)
            throw new NotSupportedException(Loc.S.ErrPs3RepackPkgUnsupportedFormat(manifest.ContentId));

        try
        {
            if (manifest.IsDebug)
                WriteDebug(manifest, items, outputPath, new PassProgress(onProgress, 2), ct);
            else
                WriteRetail(manifest, items, outputPath, new PassProgress(onProgress, 1), ct);
        }
        catch
        {
            TryDelete(outputPath);
            throw;
        }
    }

    private static void WriteDebug(Ps3PkgManifest manifest, IReadOnlyList<Ps3PkgBuildItem> items, string outputPath, PassProgress progress, CancellationToken ct)
    {
        var descriptor = BuildDescriptor(items, out long dataSize);
        long dataOffset = MetadataOffset + manifest.Metadata.Length + TrailerLength;
        var header = BuildHeader(manifest, items.Count, dataOffset, dataSize);
        var buffer = ArrayPool<byte>.Shared.Rent(CopyChunkSize);

        try
        {
            var digest = ComputeDigest(items, header, descriptor, buffer, progress, ct);

            WriteContentId(header, manifest.ContentId);
            digest.CopyTo(header, DigestOffset);

            using (var licensee = new Ps3PkgDebugKeystream(digest))
                licensee.Generate(LicenseeBlock, 1, header.AsMemory(IvOffset, HashLength));

            var headerHash = ShortHash(header);
            var metadataHash = ShortHash(manifest.Metadata);
            var metadataPad = Keystream(metadataHash, PadLength);
            var headerPad = metadataPad.ToArray();

            Ps3PkgXor.Apply(headerPad, Keystream(headerHash, PadLength));

            using var output = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20);

            output.Write(header);
            output.Write(headerHash);
            output.Write(headerPad);
            output.Write(manifest.Metadata);
            output.Write(metadataHash);
            output.Write(metadataPad);

            using (var writer = new Ps3PkgEncryptWriter(output, new Ps3PkgDebugKeystream(digest)))
                WriteData(writer, descriptor, items, buffer, progress, ct);

            output.Write(new byte[TailLength]);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static void WriteRetail(Ps3PkgManifest manifest, IReadOnlyList<Ps3PkgBuildItem> items, string outputPath, PassProgress progress, CancellationToken ct)
    {
        var descriptor = BuildDescriptor(items, out long dataSize);
        long dataOffset = MetadataOffset + manifest.Metadata.Length + TrailerLength;
        var header = BuildHeader(manifest, items.Count, dataOffset, dataSize);
        var metadata = UpdatePackageSize(manifest.Metadata, dataSize);
        var buffer = ArrayPool<byte>.Shared.Rent(CopyChunkSize);

        try
        {
            WriteContentId(header, manifest.ContentId);
            manifest.Digest.CopyTo(header, DigestOffset);
            manifest.Iv.CopyTo(header, IvOffset);

            var headerTrailer = Trailer(manifest.HeaderTrailer, header);
            var metadataTrailer = Trailer(manifest.MetadataTrailer, metadata);

            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
            using var output = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20);

            foreach (var part in new[] { header, headerTrailer, metadata, metadataTrailer })
            {
                hash.AppendData(part);
                output.Write(part);
            }

            using (var writer = new Ps3PkgEncryptWriter(output, new Ps3PkgAesKeystream(Ps3PkgReader.Ps3Key, manifest.Iv), hash))
                WriteData(writer, descriptor, items, buffer, progress, ct);

            var tail = manifest.Tail.ToArray();

            hash.GetHashAndReset().AsSpan(TrailerHashSource, TrailerHashLength).CopyTo(tail.AsSpan(TrailerHashOffset));
            output.Write(tail);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static void WriteData(Ps3PkgEncryptWriter writer, byte[] descriptor, IReadOnlyList<Ps3PkgBuildItem> items, byte[] buffer, PassProgress progress, CancellationToken ct)
    {
        writer.Write(descriptor);

        foreach (var item in items)
        {
            if (item.IsDirectory)
                continue;

            Copy(item, buffer, (data, count) => writer.Write(data.AsSpan(0, count)), progress, ct);
            writer.WriteZeros((int)(Align(item.Size) - item.Size));
        }
    }

    private static byte[] BuildDescriptor(IReadOnlyList<Ps3PkgBuildItem> items, out long dataSize)
    {
        var names = items.Select(i => Encoding.UTF8.GetBytes(i.Name)).ToArray();
        long tableLength = (long)items.Count * EntrySize;
        long length = tableLength + names.Sum(n => Align(n.Length));
        var descriptor = new byte[checked((int)length)];
        long nameOffset = tableLength;
        long position = length;

        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var entry = descriptor.AsSpan(i * EntrySize, EntrySize);

            BinaryPrimitives.WriteUInt32BigEndian(entry, (uint)nameOffset);
            BinaryPrimitives.WriteUInt32BigEndian(entry[4..], (uint)names[i].Length);
            BinaryPrimitives.WriteUInt64BigEndian(entry[8..], (ulong)position);
            BinaryPrimitives.WriteUInt64BigEndian(entry[16..], item.IsDirectory ? 0 : (ulong)item.Size);
            BinaryPrimitives.WriteUInt32BigEndian(entry[24..], item.Flags);

            names[i].CopyTo(descriptor, nameOffset);
            nameOffset += Align(names[i].Length);

            if (!item.IsDirectory)
                position += Align(item.Size);
        }

        dataSize = position;

        return descriptor;
    }

    private static byte[] BuildHeader(Ps3PkgManifest manifest, int itemCount, long dataOffset, long dataSize)
    {
        var header = new byte[HeaderSize];

        BinaryPrimitives.WriteUInt32BigEndian(header, Magic);
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(4), manifest.Revision);
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(6), manifest.Type);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(8), MetadataOffset);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0xC), manifest.MetadataCount);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0x10), (uint)(manifest.Metadata.Length + TrailerLength));
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0x14), (uint)itemCount);
        BinaryPrimitives.WriteUInt64BigEndian(header.AsSpan(0x18), (ulong)(dataOffset + dataSize + TailLength));
        BinaryPrimitives.WriteUInt64BigEndian(header.AsSpan(0x20), (ulong)dataOffset);
        BinaryPrimitives.WriteUInt64BigEndian(header.AsSpan(0x28), (ulong)dataSize);

        return header;
    }

    private static byte[] UpdatePackageSize(byte[] metadata, long dataSize)
    {
        var result = metadata.ToArray();
        int position = 0;

        while (position + PacketHeaderSize <= result.Length)
        {
            uint id = BinaryPrimitives.ReadUInt32BigEndian(result.AsSpan(position));
            int size = (int)BinaryPrimitives.ReadUInt32BigEndian(result.AsSpan(position + 4));

            if (id == PackageSizePacket && size == PackageSizeLength)
                BinaryPrimitives.WriteUInt64BigEndian(result.AsSpan(position + PacketHeaderSize), (ulong)dataSize);

            position += PacketHeaderSize + size;
        }

        return result;
    }

    private static byte[] Trailer(byte[] original, byte[] data)
    {
        var trailer = original.ToArray();

        SHA1.HashData(data).AsSpan(TrailerHashSource, TrailerHashLength).CopyTo(trailer.AsSpan(TrailerHashOffset));

        return trailer;
    }

    private static byte[] ComputeDigest(IReadOnlyList<Ps3PkgBuildItem> items, byte[] header, byte[] descriptor, byte[] buffer, PassProgress progress, CancellationToken ct)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);

        foreach (var item in items)
        {
            if (!item.IsDirectory)
                Copy(item, buffer, (data, count) => hash.AppendData(data, 0, count), progress, ct);
        }

        hash.AppendData(header);
        hash.AppendData(descriptor);

        return hash.GetHashAndReset()[..HashLength];
    }

    private static void WriteContentId(byte[] header, string contentId)
    {
        var id = Encoding.ASCII.GetBytes(contentId);

        id.AsSpan(0, Math.Min(id.Length, ContentIdLength)).CopyTo(header.AsSpan(ContentIdOffset));
    }

    private static void Copy(Ps3PkgBuildItem item, byte[] buffer, Action<byte[], int> sink, PassProgress progress, CancellationToken ct)
    {
        using var source = item.Open!();
        long remaining = item.Size;

        while (remaining > 0)
        {
            ct.ThrowIfCancellationRequested();

            int read = source.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining));

            if (read <= 0)
                throw new EndOfStreamException(item.Name);

            sink(buffer, read);
            remaining -= read;
            progress.Advance(read);
        }
    }

    private static byte[] ShortHash(byte[] data) => SHA1.HashData(data).AsSpan(ShortHashOffset, HashLength).ToArray();

    private static byte[] Keystream(byte[] key, int length)
    {
        var result = new byte[length];

        using var keystream = new Ps3PkgDebugKeystream(key);

        keystream.Generate(0, length / HashLength, result);

        return result;
    }

    private static long Align(long value) => (value + Alignment - 1) & ~(long)(Alignment - 1);

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private sealed class PassProgress(Action<long>? onProgress, int passes)
    {
        private long _done;
        private long _reported;

        public void Advance(long bytes)
        {
            _done += bytes;

            long current = _done / passes;

            if (current <= _reported)
                return;

            onProgress?.Invoke(current - _reported);
            _reported = current;
        }
    }
}