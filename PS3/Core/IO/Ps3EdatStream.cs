using Common.Localization;
using PS3.Core.Crypto;
using PS3.Core.Models;
using System.Buffers.Binary;
using System.Security.Cryptography;

namespace PS3.Core.IO;

public sealed class Ps3EdatStream : Stream
{
    private const int AesBlock = 16;
    private const int Sha1Size = 20;
    private const int MaxRunBytes = 2 * 1024 * 1024;
    private const int MaxRunBlocks = 128;

    private readonly Stream _source;
    private readonly Ps3EdatHeader _header;
    private readonly bool _leaveOpen;
    private readonly int _blockSize;
    private readonly long _totalBlocks;
    private readonly int _metaSize;
    private readonly byte[]? _table;
    private readonly byte[] _iv;
    private readonly byte[] _seedPrefix;
    private readonly Aes _master = Aes.Create();
    private readonly Aes _wrap = Aes.Create();
    private readonly Aes _blockAes = Aes.Create();
    private readonly int _runCapacity;
    private readonly byte[] _raw;
    private readonly byte[] _plain;
    private readonly byte[] _reference = new byte[Sha1Size];
    private readonly byte[] _counter = new byte[AesBlock];
    private readonly byte[] _derived = new byte[AesBlock];
    private readonly byte[] _hashSeed = new byte[AesBlock];
    private readonly byte[] _mac = new byte[Sha1Size];

    private long _runStart = -1;
    private int _runCount;
    private long _position;

    public Ps3EdatStream(Stream source, Ps3EdatHeader header, byte[] key, bool leaveOpen = false)
    {
        _source = source;
        _header = header;
        _leaveOpen = leaveOpen;
        _blockSize = (int)header.BlockSize;
        _totalBlocks = header.TotalBlocks;
        _metaSize = header.HasInlineMetadata ? 0x20 : 0x10;

        int padded = (_blockSize + AesBlock - 1) & ~(AesBlock - 1);

        _runCapacity = (int)Math.Clamp(MaxRunBytes / Math.Max(1, padded + _metaSize), 1, MaxRunBlocks);
        _raw = new byte[_runCapacity * (padded + _metaSize)];
        _plain = new byte[_runCapacity * padded];
        _iv = header.Version <= 1 ? new byte[AesBlock] : header.Digest;
        _seedPrefix = header.Version <= 1 ? new byte[12] : header.DevHash.AsSpan(0, 12).ToArray();
        _master.Key = key;
        _wrap.Key = header.Version == 4 ? Ps3EdatKeys.KeyWrap1 : Ps3EdatKeys.KeyWrap0;

        if (!header.HasInlineMetadata)
        {
            _table = new byte[checked((int)(_totalBlocks * _metaSize))];

            ReadExactAt(Ps3EdatHeader.HeaderSize, _table, _table.Length);
        }
    }

    public override bool CanRead => true;

    public override bool CanSeek => true;

    public override bool CanWrite => false;

    public override long Length => _header.FileSize;

    public override long Position { get => _position; set { ArgumentOutOfRangeException.ThrowIfNegative(value); _position = value; } }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        int done = 0;

        while (done < buffer.Length && _position < _header.FileSize)
        {
            long index = _position / _blockSize;
            int offset = (int)(_position % _blockSize);

            Load(index);

            int slot = (int)(index - _runStart);
            int count = Math.Min(buffer.Length - done, LengthOf(index) - offset);

            _plain.AsSpan(slot * PaddedBlock + offset, count).CopyTo(buffer[done..]);

            done += count;
            _position += count;
        }

        return done;
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        Position = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => _position + offset,
            SeekOrigin.End => _header.FileSize + offset,
            _ => throw new ArgumentOutOfRangeException(nameof(origin)),
        };

        return _position;
    }

    public override void Flush() { }

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _master.Dispose();
            _wrap.Dispose();
            _blockAes.Dispose();

            if (!_leaveOpen)
                _source.Dispose();
        }

        base.Dispose(disposing);
    }

    private int PaddedBlock => (_blockSize + AesBlock - 1) & ~(AesBlock - 1);

    private int LengthOf(long index) => index == _totalBlocks - 1 && _header.FileSize % _blockSize != 0 ? (int)(_header.FileSize % _blockSize) : _blockSize;

    private void Load(long index)
    {
        if (_runStart >= 0 && index >= _runStart && index < _runStart + _runCount)
            return;

        int count = (int)Math.Min(_runCapacity, _totalBlocks - index);
        int lastPadded = (LengthOf(index + count - 1) + AesBlock - 1) & ~(AesBlock - 1);
        int stride = _header.HasInlineMetadata ? _metaSize + _blockSize : _blockSize;
        long first = _header.HasInlineMetadata
            ? Ps3EdatHeader.HeaderSize + index * (long)stride
            : Ps3EdatHeader.HeaderSize + _totalBlocks * _metaSize + index * (long)_blockSize;
        int rawLength = (count - 1) * stride + (_header.HasInlineMetadata ? _metaSize : 0) + lastPadded;

        ReadExactAt(first, _raw, rawLength);

        for (int i = 0; i < count; i++)
            DecryptBlock(index + i, i, i * stride);

        _runStart = index;
        _runCount = count;
    }

    private void DecryptBlock(long index, int slot, int rawOffset)
    {
        int length = LengthOf(index);
        int padded = (length + AesBlock - 1) & ~(AesBlock - 1);
        var plain = _plain.AsSpan(slot * PaddedBlock, padded);
        ReadOnlySpan<byte> block;

        if (_header.HasInlineMetadata)
        {
            var meta = _raw.AsSpan(rawOffset, _metaSize);

            for (int i = 0; i < AesBlock; i++)
                _reference[i] = (byte)(meta[i] ^ meta[i + AesBlock]);

            meta.Slice(AesBlock, Sha1Size - AesBlock).CopyTo(_reference.AsSpan(AesBlock));
            block = _raw.AsSpan(rawOffset + _metaSize, padded);
        }
        else
        {
            Array.Copy(_table!, index * _metaSize, _reference, 0, AesBlock);
            block = _raw.AsSpan(rawOffset, padded);
        }

        if (_header.IsDebug)
        {
            block[..length].CopyTo(plain);
            return;
        }

        _seedPrefix.CopyTo(_counter, 0);
        BinaryPrimitives.WriteInt32BigEndian(_counter.AsSpan(12), (int)index);
        _master.EncryptEcb(_counter, _derived, PaddingMode.None);

        if (_header.HasHashKey)
            _master.EncryptEcb(_derived, _hashSeed, PaddingMode.None);
        else
            _derived.CopyTo(_hashSeed, 0);

        var dataKey = _derived;
        var hashKey = _hashSeed;

        if (_header.HasWrappedKey)
        {
            dataKey = _wrap.DecryptEcb(_derived, PaddingMode.None);
            hashKey = _wrap.DecryptEcb(_hashSeed, PaddingMode.None);
        }

        if (!VerifyBlock(hashKey, block))
            throw new InvalidDataException(Loc.S.ErrPs3EdatCorrupt);

        if (_header.IsNoCrypto)
        {
            block[..length].CopyTo(plain);
        }
        else
        {
            _blockAes.Key = dataKey;
            _blockAes.DecryptCbc(block, _iv, plain, PaddingMode.None);
        }
    }

    private bool VerifyBlock(byte[] hashKey, ReadOnlySpan<byte> block)
    {
        if (!_header.HasHashKey)
        {
            using var cmac = new Ps3Cmac(hashKey);
            cmac.ComputeHash(block, _mac);
            return CryptographicOperations.FixedTimeEquals(_mac.AsSpan(0, AesBlock), _reference.AsSpan(0, AesBlock));
        }

        HMACSHA1.HashData(hashKey, block, _mac);

        int compared = _header.HasInlineMetadata ? Sha1Size : AesBlock;

        return CryptographicOperations.FixedTimeEquals(_mac.AsSpan(0, compared), _reference.AsSpan(0, compared));
    }

    private void ReadExactAt(long position, byte[] buffer, int count)
    {
        _source.Position = position;
        _source.ReadExactly(buffer, 0, count);
    }
}