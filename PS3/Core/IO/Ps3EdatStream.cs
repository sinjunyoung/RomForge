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
    private readonly byte[] _metaBuffer = new byte[0x20];
    private readonly byte[] _encrypted;
    private readonly byte[] _plain;
    private readonly byte[] _reference = new byte[Sha1Size];
    private readonly byte[] _counter = new byte[AesBlock];
    private readonly byte[] _derived = new byte[AesBlock];
    private readonly byte[] _hashSeed = new byte[AesBlock];
    private readonly byte[] _mac = new byte[Sha1Size];

    private long _cachedIndex = -1;
    private int _cachedLength;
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

        _encrypted = new byte[padded];
        _plain = new byte[padded];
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

            int count = Math.Min(buffer.Length - done, _cachedLength - offset);

            _plain.AsSpan(offset, count).CopyTo(buffer[done..]);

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

    private void Load(long index)
    {
        if (index == _cachedIndex)
            return;

        int length = _blockSize;

        if (index == _totalBlocks - 1 && _header.FileSize % _blockSize != 0)
            length = (int)(_header.FileSize % _blockSize);

        int padded = (length + AesBlock - 1) & ~(AesBlock - 1);

        if (_header.HasInlineMetadata)
        {
            long position = Ps3EdatHeader.HeaderSize + index * (_metaSize + (long)_blockSize);

            ReadExactAt(position, _metaBuffer, _metaSize);
            ReadExactAt(position + _metaSize, _encrypted, padded);

            for (int i = 0; i < AesBlock; i++)
                _reference[i] = (byte)(_metaBuffer[i] ^ _metaBuffer[i + AesBlock]);

            Array.Copy(_metaBuffer, AesBlock, _reference, AesBlock, Sha1Size - AesBlock);
        }
        else
        {
            Array.Copy(_table!, index * _metaSize, _reference, 0, AesBlock);
            ReadExactAt(Ps3EdatHeader.HeaderSize + _totalBlocks * _metaSize + index * _blockSize, _encrypted, padded);
        }

        var block = _encrypted.AsSpan(0, padded);

        if (_header.IsDebug)
        {
            block[..length].CopyTo(_plain);
            Cache(index, length);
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
            block[..length].CopyTo(_plain);
        else
        {
            _blockAes.Key = dataKey;
            _blockAes.DecryptCbc(block, _iv, _plain.AsSpan(0, padded), PaddingMode.None);
        }

        Cache(index, length);
    }

    private void Cache(long index, int length)
    {
        _cachedIndex = index;
        _cachedLength = length;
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