using N3DS.Core.Models;
using N3DS.Core.Services;
using System.Buffers;
using ZstdSharp;

namespace N3DS.Core.IO;

public class ZcciDecompressStream : Stream
{
    private readonly Stream _base;
    private readonly List<(long compOffset, int compSize, int decompSize)> _blocks;
    private readonly long[] _blockStarts;
    private readonly long _totalSize;
    private readonly Decompressor _decompressor = new();
    private readonly byte[] _cache;

    private int _cachedBlockIndex = -1;

    public ZcciDecompressStream(Stream baseStream, Z3dsHeader header)
    {
        _base = baseStream;
        _totalSize = header.UncompressedSize;

        long compressedDataOffset = header.HeaderSize + header.MetadataSize;
        long compressedDataLength = header.CompressedSize;
        var entries = Z3dsFormat.ParseSeekTable(_base, compressedDataOffset, compressedDataLength);

        _blocks = new List<(long, int, int)>(entries.Count);
        _blockStarts = new long[entries.Count];

        long offset = compressedDataOffset;
        long decompStart = 0;
        int maxDecompSize = 0;
        int blockIndex = 0;

        foreach (var e in entries)
        {
            _blocks.Add((offset, (int)e.CompressedSize, (int)e.DecompressedSize));
            _blockStarts[blockIndex++] = decompStart;

            offset += e.CompressedSize;
            decompStart += e.DecompressedSize;
            maxDecompSize = Math.Max(maxDecompSize, (int)e.DecompressedSize);
        }

        _cache = new byte[maxDecompSize];
    }

    public override long Length => _totalSize;

    public override long Position { get; set; }

    public override bool CanRead => true;

    public override bool CanSeek => true;

    public override bool CanWrite => false;

    public override int Read(byte[] buffer, int offset, int count)
    {
        if (Position >= _totalSize)
            return 0;

        count = (int)Math.Min(count, _totalSize - Position);

        int totalRead = 0;

        while (totalRead < count)
        {
            int blockIndex = FindBlock(Position);

            if (blockIndex < 0)
                break;

            if (_cachedBlockIndex != blockIndex)
            {
                var (compOffset, compSize, decompSize) = _blocks[blockIndex];
                byte[] compBuf = ArrayPool<byte>.Shared.Rent(compSize);

                try
                {
                    _base.Position = compOffset;
                    _base.ReadExactly(compBuf, 0, compSize);

                    _cachedBlockIndex = -1;
                    _decompressor.Unwrap(compBuf.AsSpan(0, compSize), _cache.AsSpan(0, decompSize));
                    _cachedBlockIndex = blockIndex;
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(compBuf);
                }
            }

            int blockOffset = (int)(Position - _blockStarts[blockIndex]);
            int canRead = Math.Min(count - totalRead, _blocks[blockIndex].decompSize - blockOffset);

            Buffer.BlockCopy(_cache, blockOffset, buffer, offset + totalRead, canRead);

            totalRead += canRead;
            Position += canRead;
        }

        return totalRead;
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        Position = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => Position + offset,
            SeekOrigin.End => _totalSize + offset,
            _ => Position
        };
        return Position;
    }

    public override void Flush() { }

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _decompressor.Dispose();
            _base.Dispose();
        }

        base.Dispose(disposing);
    }

    private int FindBlock(long position)
    {
        if (_blockStarts.Length == 0 || position < 0)
            return -1;

        int index = Array.BinarySearch(_blockStarts, position);

        if (index < 0)
            index = ~index - 1;

        while (index < _blocks.Count && _blocks[index].decompSize == 0)
            index++;

        return index < _blocks.Count ? index : -1;
    }
}