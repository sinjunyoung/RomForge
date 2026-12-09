using System.Numerics;

namespace PS3.Core.IO;

public sealed class Ps3PkgDecryptStream(Stream source, long dataOffset, long length, IPs3PkgKeystream keystream, bool leaveOpen = false) : Stream
{
    private const int BlockSize = 16;
    private const int MaxChunk = 1024 * 1024;
    private readonly byte[] _buffer = new byte[MaxChunk + BlockSize];

    private long _position;

    public override bool CanRead => true;

    public override bool CanSeek => true;

    public override bool CanWrite => false;

    public override long Length => length;

    public override long Position { get => _position; set { ArgumentOutOfRangeException.ThrowIfNegative(value); _position = value; } }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        long remaining = length - _position;

        if (remaining <= 0 || buffer.Length == 0)
            return 0;

        int total = (int)Math.Min(buffer.Length, remaining);
        int done = 0;

        while (done < total)
        {
            int chunk = Math.Min(total - done, MaxChunk);

            source.Position = dataOffset + _position;

            int read = source.Read(buffer.Slice(done, chunk));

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
            SeekOrigin.End => length + offset,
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
            keystream.Dispose();

            if (!leaveOpen)
                source.Dispose();
        }

        base.Dispose(disposing);
    }

    private void ApplyKeystream(Span<byte> data, long position)
    {
        long firstBlock = position / BlockSize;
        int skip = (int)(position % BlockSize);
        int blocks = (skip + data.Length + BlockSize - 1) / BlockSize;

        keystream.Generate(firstBlock, blocks, _buffer.AsMemory(0, blocks * BlockSize));

        Xor(data, _buffer.AsSpan(skip, data.Length));
    }

    private static void Xor(Span<byte> data, ReadOnlySpan<byte> key)
    {
        int i = 0;

        if (Vector.IsHardwareAccelerated)
        {
            int width = Vector<byte>.Count;

            for (; i <= data.Length - width; i += width)
                (new Vector<byte>(data[i..]) ^ new Vector<byte>(key[i..])).CopyTo(data[i..]);
        }

        for (; i < data.Length; i++)
            data[i] ^= key[i];
    }
}