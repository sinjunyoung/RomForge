using System.Buffers.Binary;
using System.Security.Cryptography;

namespace PS3.Core.IO;

public sealed class Ps3PkgCtrStream : Stream
{
    private const int BlockSize = 16;
    private const int MaxChunk = 64 * 1024;

    private readonly Stream _source;
    private readonly long _dataOffset;
    private readonly long _length;
    private readonly Aes _aes;
    private readonly UInt128 _iv;
    private readonly bool _leaveOpen;
    private readonly byte[] _counters = new byte[MaxChunk + BlockSize];
    private readonly byte[] _keystream = new byte[MaxChunk + BlockSize];

    private long _position;

    public Ps3PkgCtrStream(Stream source, long dataOffset, long length, byte[] key, byte[] iv, bool leaveOpen = false)
    {
        _source = source;
        _leaveOpen = leaveOpen;
        _dataOffset = dataOffset;
        _length = length;
        _iv = BinaryPrimitives.ReadUInt128BigEndian(iv);
        _aes = Aes.Create();
        _aes.Key = key;
    }

    public override bool CanRead => true;

    public override bool CanSeek => true;

    public override bool CanWrite => false;

    public override long Length => _length;

    public override long Position { get => _position; set { ArgumentOutOfRangeException.ThrowIfNegative(value); _position = value; } }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        long remaining = _length - _position;

        if (remaining <= 0 || buffer.Length == 0)
            return 0;

        int total = (int)Math.Min(buffer.Length, remaining);
        int done = 0;

        while (done < total)
        {
            int chunk = Math.Min(total - done, MaxChunk);

            _source.Position = _dataOffset + _position;

            int read = _source.Read(buffer.Slice(done, chunk));

            if (read <= 0)
                break;

            ApplyKeystream(buffer.Slice(done, read), _position);

            _position += read;
            done += read;
        }

        return done;
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        long target = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => _position + offset,
            SeekOrigin.End => _length + offset,
            _ => throw new ArgumentOutOfRangeException(nameof(origin)),
        };

        Position = target;

        return _position;
    }

    public override void Flush() { }

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _aes.Dispose();

            if (!_leaveOpen)
                _source.Dispose();
        }

        base.Dispose(disposing);
    }

    private void ApplyKeystream(Span<byte> data, long position)
    {
        long firstBlock = position / BlockSize;
        int skip = (int)(position % BlockSize);
        int blocks = (skip + data.Length + BlockSize - 1) / BlockSize;
        int bytes = blocks * BlockSize;
        UInt128 counter = _iv + (UInt128)firstBlock;

        for (int i = 0; i < blocks; i++)
            BinaryPrimitives.WriteUInt128BigEndian(_counters.AsSpan(i * BlockSize, BlockSize), counter + (UInt128)i);

        _aes.EncryptEcb(_counters.AsSpan(0, bytes), _keystream.AsSpan(0, bytes), PaddingMode.None);

        for (int i = 0; i < data.Length; i++)
            data[i] ^= _keystream[skip + i];
    }
}