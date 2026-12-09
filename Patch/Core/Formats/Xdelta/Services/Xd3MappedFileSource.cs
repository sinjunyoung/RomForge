using Patch.Core.Formats.Xdelta.Models;
using System.IO.MemoryMappedFiles;

namespace Patch.Core.Formats.Xdelta.Services;

public sealed unsafe class Xd3MappedFileSource : IXd3Source, IDisposable
{
    private readonly FileStream? _file;
    private readonly MemoryMappedFile? _mmf;
    private readonly MemoryMappedViewAccessor? _accessor;
    private readonly byte* _ptr;

    public Xd3MappedFileSource(string path) : this(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.RandomAccess))
    {
    }

    public Xd3MappedFileSource(FileStream file)
    {
        _file = file;
        Length = file.Length;

        if (Length == 0)
            return;

        try
        {
            _mmf = MemoryMappedFile.CreateFromFile(file, mapName: null, capacity: 0, MemoryMappedFileAccess.Read, HandleInheritability.None, leaveOpen: true);
            _accessor = _mmf.CreateViewAccessor(0, Length, MemoryMappedFileAccess.Read);
            _accessor.SafeMemoryMappedViewHandle.AcquirePointer(ref _ptr);
            _ptr += _accessor.PointerOffset;
        }
        catch
        {
            _accessor?.Dispose();
            _mmf?.Dispose();
            file.Dispose();
            throw;
        }
    }

    public long Length { get; }

    public ReadOnlySpan<byte> GetSpan(long offset, int length)
    {
        if (offset < 0 || length < 0 || offset + length > Length)
            throw new Xd3Exception("source file too short");

        if (length == 0)
            return ReadOnlySpan<byte>.Empty;

        return new ReadOnlySpan<byte>(_ptr + offset, length);
    }

    public void Dispose()
    {
        if (_accessor is not null)
        {
            _accessor.SafeMemoryMappedViewHandle.ReleasePointer();
            _accessor.Dispose();
            _mmf!.Dispose();
        }

        _file?.Dispose();
    }
}
