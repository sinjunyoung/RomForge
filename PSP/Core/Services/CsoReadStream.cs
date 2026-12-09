namespace PSP.Core.Services;

public sealed class CsoReadStream(CsoReader reader) : Stream
{
    private readonly byte[] _block = new byte[reader.BlockSize];
    private int _cachedBlock = -1;
    private int _cachedLength;

    public override bool CanRead => true;

    public override bool CanSeek => true;

    public override bool CanWrite => false;

    public override long Length => reader.UncompressedSize;

    public override long Position { get; set; }

    public override int Read(byte[] buffer, int offset, int count)
    {
        int bytesRead = 0;

        while (bytesRead < count && Position < Length)
        {
            int blockIndex = (int)(Position / reader.BlockSize);
            int posInBlock = (int)(Position % reader.BlockSize);

            if (_cachedBlock != blockIndex)
            {
                _cachedLength = reader.ReadBlock(blockIndex, _block);
                _cachedBlock = blockIndex;
            }

            int toRead = Math.Min(count - bytesRead, _cachedLength - posInBlock);

            if (toRead <= 0)
                throw new EndOfStreamException();

            Array.Copy(_block, posInBlock, buffer, offset + bytesRead, toRead);

            bytesRead += toRead;
            Position += toRead;
        }

        return bytesRead;
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        Position = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => Position + offset,
            SeekOrigin.End => Length + offset,
            _ => Position
        };

        Position = Math.Clamp(Position, 0, Length);

        return Position;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            reader.Dispose();

        base.Dispose(disposing);
    }

    public override void Flush() { }

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
