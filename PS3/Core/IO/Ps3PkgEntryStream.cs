using PS3.Core.Models;
using PS3.Core.Services;

namespace PS3.Core.IO;

public sealed class Ps3PkgEntryStream(Ps3PkgReader reader, Ps3PkgEntry entry) : Stream
{
    private long _position;

    public override bool CanRead => true;

    public override bool CanSeek => true;

    public override bool CanWrite => false;

    public override long Length => entry.Size;

    public override long Position { get => _position; set { ArgumentOutOfRangeException.ThrowIfNegative(value); _position = value; } }

    public override int Read(byte[] buffer, int offset, int count)
    {
        int read = reader.ReadAt(entry, _position, buffer, offset, count);

        _position += read;

        return read;
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        Position = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => _position + offset,
            SeekOrigin.End => entry.Size + offset,
            _ => throw new ArgumentOutOfRangeException(nameof(origin)),
        };

        return _position;
    }

    public override void Flush() { }

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
