using Patch.Core.Formats.Xdelta.Models;
using System.Runtime.InteropServices;

namespace Patch.Core.Formats.Xdelta.Services;

public sealed unsafe class Xd3NativeBufferSource : IXd3Source, IDisposable
{
    private byte* _ptr;

    public Xd3NativeBufferSource(long length)
    {
        Length = length;

        if (length > 0)
            _ptr = (byte*)NativeMemory.Alloc((nuint)length);
    }

    public long Length { get; }

    public Span<byte> GetWritableSpan(long offset, int length)
    {
        if (offset < 0 || length < 0 || offset + length > Length)
            throw new ArgumentOutOfRangeException(nameof(offset));

        return length == 0 ? Span<byte>.Empty : new Span<byte>(_ptr + offset, length);
    }

    public ReadOnlySpan<byte> GetSpan(long offset, int length)
    {
        if (offset < 0 || length < 0 || offset + length > Length)
            throw new Xd3Exception("source file too short");

        return length == 0 ? ReadOnlySpan<byte>.Empty : new ReadOnlySpan<byte>(_ptr + offset, length);
    }

    public void Dispose()
    {
        if (_ptr == null)
            return;

        NativeMemory.Free(_ptr);
        _ptr = null;
    }
}
