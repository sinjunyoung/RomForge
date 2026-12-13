using Common.Localization;
using K4os.Compression.LZ4;
using LibDeflate;
using PSP.Core.Models;
using System.Buffers;
using System.Buffers.Binary;

namespace PSP.Core.Services;

public sealed class CsoReader : IDisposable
{
    private const int HeaderSize = 0x18;
    private const int BufferSize = 1 << 16;
    private const uint UncompressedFlag = 0x80000000u;
    private const uint OffsetMask = 0x7FFFFFFFu;

    private readonly BufferedStream _input;
    private readonly bool _leaveOpen;
    private readonly uint[] _index;
    private readonly byte[] _compressed;
    private readonly DeflateDecompressor? _deflate;
    private long _position;

    public CsoHeader Header { get; }

    public bool IsZso { get; }

    public bool IsLz4 => IsZso || Header.Version == 2;

    public int BlockCount { get; }

    public int BlockSize => (int)Header.BlockSize;

    public long UncompressedSize => (long)Header.UncompressedSize;

    private CsoReader(BufferedStream input, bool leaveOpen, CsoHeader header, bool isZso, uint[] index)
    {
        _input = input;
        _leaveOpen = leaveOpen;
        _index = index;
        _position = input.Position;

        Header = header;
        IsZso = isZso;
        BlockCount = index.Length - 1;

        _compressed = new byte[header.BlockSize * 2];
        _deflate = IsLz4 ? null : new DeflateDecompressor();
    }

    public static CsoReader Open(Stream input, bool leaveOpen)
    {
        var buffered = new BufferedStream(input, BufferSize);

        try
        {
            Span<byte> head = stackalloc byte[HeaderSize];

            buffered.ReadExactly(head);

            bool isZso = head[..4].SequenceEqual(CsoHeader.MagicZSO);

            if (!isZso && !head[..4].SequenceEqual(CsoHeader.MagicCSO))
                throw new InvalidDataException(Loc.S.ErrCsoMagicMismatch);

            var header = new CsoHeader
            {
                HeaderSize = BinaryPrimitives.ReadUInt32LittleEndian(head[4..]),
                UncompressedSize = BinaryPrimitives.ReadUInt64LittleEndian(head[8..]),
                BlockSize = BinaryPrimitives.ReadUInt32LittleEndian(head[16..]),
                Version = head[20],
                IndexShift = head[21],
            };

            if (header.BlockSize == 0 || header.BlockSize > 0x1000000 || header.IndexShift > 31)
                throw new InvalidDataException(Loc.S.ErrNotFormatFile("CSO"));

            ulong blocks = header.UncompressedSize / header.BlockSize + (header.UncompressedSize % header.BlockSize != 0 ? 1UL : 0UL);

            if (blocks >= int.MaxValue / 4 || (blocks + 1) * 4 > (ulong)(buffered.Length - buffered.Position))
                throw new InvalidDataException(Loc.S.ErrNotFormatFile("CSO"));

            int blockCount = (int)blocks;
            var indexBytes = new byte[(blockCount + 1) * 4];
            var index = new uint[blockCount + 1];

            buffered.ReadExactly(indexBytes);

            for (int i = 0; i <= blockCount; i++)
                index[i] = BinaryPrimitives.ReadUInt32LittleEndian(indexBytes.AsSpan(i * 4));

            return new CsoReader(buffered, leaveOpen, header, isZso, index);
        }
        catch
        {
            if (!leaveOpen)
                buffered.Dispose();

            throw;
        }
    }

    public int ReadBlock(int blockIndex, byte[] destination)
    {
        uint entry = _index[blockIndex];
        long offset = (long)(entry & OffsetMask) << Header.IndexShift;
        long nextOffset = (long)(_index[blockIndex + 1] & OffsetMask) << Header.IndexShift;
        int blockLen = (int)(nextOffset - offset);

        if (offset != _position)
            _input.Seek(offset, SeekOrigin.Begin);

        _input.ReadExactly(_compressed.AsSpan(0, blockLen));

        _position = offset + blockLen;

        if ((entry & UncompressedFlag) != 0)
        {
            int rawSize = (int)Math.Min(BlockSize, UncompressedSize - (long)blockIndex * BlockSize);

            _compressed.AsSpan(0, rawSize).CopyTo(destination);

            return rawSize;
        }

        int maxTrim = (int)Math.Min((1u << Header.IndexShift) - 1, (uint)blockLen);

        return IsLz4 ? DecodeLz4(blockIndex, blockLen, maxTrim, offset, nextOffset, destination) : DecodeDeflate(blockIndex, blockLen, maxTrim, destination);
    }

    public void Dispose()
    {
        _deflate?.Dispose();

        if (!_leaveOpen)
            _input.Dispose();
    }

    private int DecodeLz4(int blockIndex, int blockLen, int maxTrim, long offset, long nextOffset, byte[] destination)
    {
        for (int trim = 0; trim <= maxTrim; trim++)
        {
            int decoded = LZ4Codec.Decode(_compressed, 0, blockLen - trim, destination, 0, BlockSize);

            if (decoded >= 0)
                return decoded;
        }

        throw new InvalidDataException(Loc.S.ErrBlockLz4DecodeFailed(blockIndex, BlockCount, blockLen, offset, nextOffset, Header.IndexShift, Header.UncompressedSize, Header.BlockSize));
    }

    private int DecodeDeflate(int blockIndex, int blockLen, int maxTrim, byte[] destination)
    {
        for (int trim = 0; trim <= maxTrim; trim++)
        {
            var status = _deflate!.Decompress(_compressed.AsSpan(0, blockLen - trim), BlockSize, out IMemoryOwner<byte>? owned);

            if (status != OperationStatus.Done || owned is null)
                continue;

            using (owned)
            {
                owned.Memory.Span.CopyTo(destination);

                return owned.Memory.Length;
            }
        }

        throw new InvalidDataException(Loc.S.ErrBlockDecompressFailed(blockIndex));
    }
}
