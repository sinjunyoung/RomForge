using Patch.Core.Formats.Xdelta.Models;

namespace Patch.Core.Formats.Xdelta.Services;

public sealed class Xd3MemorySource(byte[] data) : IXd3Source
{
    public long Length => data.Length;

    public ReadOnlySpan<byte> GetSpan(long offset, int length)
    {
        if (offset < 0 || length < 0 || offset + length > data.Length)
            throw new Xd3Exception("source file too short");

        return new ReadOnlySpan<byte>(data, (int)offset, length);
    }
}
