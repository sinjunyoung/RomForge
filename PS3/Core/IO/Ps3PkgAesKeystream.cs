using System.Buffers.Binary;
using System.Security.Cryptography;

namespace PS3.Core.IO;

public sealed class Ps3PkgAesKeystream : IPs3PkgKeystream
{
    private const int BlockSize = 16;

    private readonly Aes _aes;
    private readonly UInt128 _iv;

    private byte[] _counters = [];

    public Ps3PkgAesKeystream(byte[] key, byte[] iv)
    {
        _iv = BinaryPrimitives.ReadUInt128BigEndian(iv);
        _aes = Aes.Create();
        _aes.Key = key;
    }

    public void Generate(long firstBlock, int blockCount, Memory<byte> destination)
    {
        int bytes = blockCount * BlockSize;

        if (_counters.Length < bytes)
            _counters = new byte[bytes];

        UInt128 counter = _iv + (UInt128)firstBlock;

        for (int i = 0; i < blockCount; i++)
            BinaryPrimitives.WriteUInt128BigEndian(_counters.AsSpan(i * BlockSize, BlockSize), counter + (UInt128)i);

        _aes.EncryptEcb(_counters.AsSpan(0, bytes), destination.Span[..bytes], PaddingMode.None);
    }

    public void Dispose() => _aes.Dispose();
}