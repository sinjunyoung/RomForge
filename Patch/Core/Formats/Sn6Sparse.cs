using Common.Models;
using Patch.Core.Models;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace Patch.Core.Formats;

public static class Sn6Sparse
{
    private static ReadOnlySpan<byte> Magic => "SN6SPV1\0"u8;

    public static bool HasMagic(ReadOnlySpan<byte> data) => data.StartsWith(Magic);

    public static Task<PatchedContent> PrepareAsync(Func<Stream> openSource, long sourceLength, Func<Stream> openPatch, CancellationToken ct) => Task.Run(() =>
    {
        var plan = Parse(ReadAll(openPatch));

        if (sourceLength != plan.BaseSize)
            throw new InvalidDataException($"base size mismatch: expected {plan.BaseSize:N0}, actual {sourceLength:N0}");

        VerifyBase(openSource, plan, ct);

        return new PatchedContent(plan.TargetSize, () => new SparseStream(openSource(), plan));
    }, ct);

    public static Task<byte[]> ApplyPatchAsync(byte[] sourceData, byte[] patchData, IProgress<ProgressInfo>? progress = null, CancellationToken ct = default) => Task.Run(() =>
    {
        var plan = Parse(patchData);

        if (plan.TargetSize > Array.MaxLength)
            throw new NotSupportedException("target is larger than 2 GB");

        if (sourceData.Length != plan.BaseSize)
            throw new InvalidDataException($"base size mismatch: expected {plan.BaseSize:N0}, actual {sourceData.Length:N0}");

        VerifyBase(() => new MemoryStream(sourceData, false), plan, ct);

        using var stream = new SparseStream(new MemoryStream(sourceData, false), plan);

        byte[] result = new byte[plan.TargetSize];

        stream.ReadExactly(result);

        return result;
    }, ct);

    private static byte[] ReadAll(Func<Stream> open)
    {
        using var stream = open();
        using var buffer = new MemoryStream();

        stream.CopyTo(buffer);

        return buffer.ToArray();
    }

    private static Plan Parse(byte[] patch)
    {
        if (!HasMagic(patch))
            throw new InvalidDataException("not an SN6 sparse binary patch");

        if (patch.Length < 16)
            throw new InvalidDataException("truncated patch header");

        ulong headerSize = BinaryPrimitives.ReadUInt64LittleEndian(patch.AsSpan(8, 8));

        if (headerSize > (ulong)(patch.Length - 16))
            throw new InvalidDataException("truncated patch header");

        using var document = JsonDocument.Parse(patch.AsMemory(16, (int)headerSize));
        var root = document.RootElement;

        if (root.GetProperty("schema").GetInt32() != 1 || root.GetProperty("format").GetString() != "sn6_sparse_binary_patch")
            throw new InvalidDataException("unsupported sparse patch schema");

        var baseElement = root.GetProperty("base");
        long targetSize = root.GetProperty("target").GetProperty("size").GetInt64();
        var elements = root.GetProperty("segments");
        var segments = new Segment[elements.GetArrayLength()];
        int payloadOffset = 16 + (int)headerSize;
        long previousEnd = 0;
        int index = 0;

        foreach (var element in elements.EnumerateArray())
        {
            long offset = element.GetProperty("offset").GetInt64();
            long length = element.GetProperty("length").GetInt64();
            int compressedLength = element.GetProperty("compressed_length").GetInt32();

            if (offset < previousEnd || length < 0 || length > Array.MaxLength || offset + length > targetSize)
                throw new InvalidDataException("invalid or overlapping patch segment");

            if ((long)payloadOffset + compressedLength > patch.Length)
                throw new InvalidDataException("truncated patch payload");

            segments[index++] = new Segment(offset, (int)length, compressedLength, payloadOffset, element.GetProperty("sha256").GetString() ?? string.Empty);

            payloadOffset += compressedLength;
            previousEnd = offset + length;
        }

        if (payloadOffset != patch.Length)
            throw new InvalidDataException("unexpected trailing patch data");

        return new Plan
        {
            Patch = patch,
            BaseSize = baseElement.GetProperty("size").GetInt64(),
            BaseSha256 = baseElement.GetProperty("sha256").GetString() ?? string.Empty,
            TargetSize = targetSize,
            Segments = segments
        };
    }

    private static void VerifyBase(Func<Stream> openSource, Plan plan, CancellationToken ct)
    {
        using var stream = openSource();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        byte[] buffer = new byte[1 << 20];
        int read;

        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
        {
            ct.ThrowIfCancellationRequested();

            hash.AppendData(buffer, 0, read);
        }

        string actual = Convert.ToHexString(hash.GetHashAndReset());

        if (!actual.Equals(plan.BaseSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"base SHA-256 mismatch: {actual}");
    }

    internal readonly record struct Segment(long Offset, int Length, int CompressedLength, int PayloadOffset, string Sha256)
    {
        public long End => Offset + Length;
    }

    internal sealed class Plan
    {
        public required byte[] Patch { get; init; }

        public required long BaseSize { get; init; }

        public required string BaseSha256 { get; init; }

        public required long TargetSize { get; init; }

        public required Segment[] Segments { get; init; }
    }

    private sealed class SparseStream(Stream source, Plan plan) : Stream
    {
        private long _position;
        private int _segmentIndex;
        private int _loadedIndex = -1;
        private byte[]? _loaded;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => plan.TargetSize;

        public override long Position
        {
            get => _position;
            set => throw new NotSupportedException();
        }

        public override void Flush() { }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            int count = (int)Math.Min(buffer.Length, plan.TargetSize - _position);

            if (count <= 0)
                return 0;

            var span = buffer[..count];
            int fromBase = (int)Math.Max(0, Math.Min(count, plan.BaseSize - _position));

            if (fromBase > 0)
                source.ReadExactly(span[..fromBase]);

            span[fromBase..].Clear();

            Overlay(span);

            _position += count;

            return count;
        }

        private void Overlay(Span<byte> span)
        {
            long start = _position;
            long end = start + span.Length;

            while (_segmentIndex < plan.Segments.Length && plan.Segments[_segmentIndex].End <= start)
                _segmentIndex++;

            for (int i = _segmentIndex; i < plan.Segments.Length; i++)
            {
                var segment = plan.Segments[i];

                if (segment.Offset >= end)
                    break;

                long from = Math.Max(start, segment.Offset);
                long to = Math.Min(end, segment.End);

                if (to <= from)
                    continue;

                byte[] data = Load(i);

                data.AsSpan((int)(from - segment.Offset), (int)(to - from)).CopyTo(span[(int)(from - start)..]);
            }
        }

        private byte[] Load(int index)
        {
            if (_loadedIndex == index && _loaded is not null)
                return _loaded;

            var segment = plan.Segments[index];
            var data = new byte[segment.Length];

            using (var compressed = new MemoryStream(plan.Patch, segment.PayloadOffset, segment.CompressedLength, writable: false))
            using (var zlib = new ZLibStream(compressed, CompressionMode.Decompress))
            {
                zlib.ReadExactly(data);

                if (zlib.ReadByte() != -1)
                    throw new InvalidDataException("decompressed segment length mismatch");
            }

            if (!Convert.ToHexString(SHA256.HashData(data)).Equals(segment.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("decompressed segment SHA-256 mismatch");

            _loaded = data;
            _loadedIndex = index;

            return data;
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                source.Dispose();

            base.Dispose(disposing);
        }
    }
}