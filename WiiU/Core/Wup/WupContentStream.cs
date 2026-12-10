namespace WiiU.Core.Wup;

internal sealed class WupContentStream(IReadOnlyList<WupFstNode> files) : Stream
{
    private const int FileAlignment = 0x20;

    private int _nextFile;
    private Stream? _current;
    private long _fileRemaining;
    private long _paddingRemaining;

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        int filled = 0;

        while (filled < buffer.Length)
        {
            if (_current is not null)
            {
                if (_fileRemaining > 0)
                {
                    int wanted = (int)Math.Min(buffer.Length - filled, _fileRemaining);
                    int read = _current.Read(buffer.Slice(filled, wanted));

                    if (read <= 0)
                        throw new EndOfStreamException();

                    filled += read;
                    _fileRemaining -= read;

                    continue;
                }

                _current.Dispose();
                _current = null;
            }

            if (_paddingRemaining > 0)
            {
                int padding = (int)Math.Min(buffer.Length - filled, _paddingRemaining);

                buffer.Slice(filled, padding).Clear();
                filled += padding;
                _paddingRemaining -= padding;

                continue;
            }

            if (_nextFile >= files.Count)
                break;

            WupFstNode node = files[_nextFile++];

            _current = node.File!.OpenRead();
            _fileRemaining = node.Length;
            _paddingRemaining = (node.Length + FileAlignment - 1) / FileAlignment * FileAlignment - node.Length;
        }

        return filled;
    }

    public override void Flush() { }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _current?.Dispose();
            _current = null;
        }

        base.Dispose(disposing);
    }
}