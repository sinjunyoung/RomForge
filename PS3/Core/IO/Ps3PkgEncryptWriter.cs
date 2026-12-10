using System.Security.Cryptography;

namespace PS3.Core.IO;

public sealed class Ps3PkgEncryptWriter(Stream output, IPs3PkgKeystream keystream, IncrementalHash? hash = null) : IDisposable
{
    private const int BlockSize = 16;
    private const int MaxChunk = 1024 * 1024;

    private readonly byte[] _data = new byte[MaxChunk];
    private readonly byte[] _key = new byte[MaxChunk + BlockSize];

    private long _position;

    public void Write(ReadOnlySpan<byte> source)
    {
        while (!source.IsEmpty)
        {
            int chunk = Math.Min(source.Length, MaxChunk);
            var data = _data.AsSpan(0, chunk);
            long firstBlock = _position / BlockSize;
            int skip = (int)(_position % BlockSize);
            int blocks = (skip + chunk + BlockSize - 1) / BlockSize;

            source[..chunk].CopyTo(data);
            keystream.Generate(firstBlock, blocks, _key.AsMemory(0, blocks * BlockSize));
            Ps3PkgXor.Apply(data, _key.AsSpan(skip, chunk));
            hash?.AppendData(data);
            output.Write(data);

            _position += chunk;
            source = source[chunk..];
        }
    }

    public void WriteZeros(int count)
    {
        Span<byte> zeros = stackalloc byte[BlockSize];

        zeros.Clear();

        while (count > 0)
        {
            int chunk = Math.Min(count, BlockSize);

            Write(zeros[..chunk]);
            count -= chunk;
        }
    }

    public void Dispose() => keystream.Dispose();
}