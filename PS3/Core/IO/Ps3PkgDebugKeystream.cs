using System.Buffers.Binary;
using System.Security.Cryptography;

namespace PS3.Core.IO;

public sealed class Ps3PkgDebugKeystream : IPs3PkgKeystream
{
    private const int BlockSize = 16;
    private const int InputSize = 64;
    private const int HashSize = 20;
    private const int CounterOffset = 56;

    private readonly byte[] _input = new byte[InputSize];
    private readonly byte[] _hash = new byte[HashSize];

    public Ps3PkgDebugKeystream(ReadOnlySpan<byte> qaDigest)
    {
        var first = qaDigest[..8];
        var second = qaDigest.Slice(8, 8);

        first.CopyTo(_input.AsSpan(0));
        first.CopyTo(_input.AsSpan(8));
        second.CopyTo(_input.AsSpan(16));
        second.CopyTo(_input.AsSpan(24));
    }

    public void Generate(long firstBlock, int blockCount, Span<byte> destination)
    {
        for (int i = 0; i < blockCount; i++)
        {
            BinaryPrimitives.WriteUInt64BigEndian(_input.AsSpan(CounterOffset), (ulong)(firstBlock + i));
            SHA1.HashData(_input, _hash);
            _hash.AsSpan(0, BlockSize).CopyTo(destination.Slice(i * BlockSize, BlockSize));
        }
    }

    public void Dispose() { }
}