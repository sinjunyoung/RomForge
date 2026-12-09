using System.Security.Cryptography;

namespace PS3.Core.Crypto;

internal sealed class Ps3Cmac : IDisposable
{
    private const int BlockSize = 16;

    private readonly Aes _aes = Aes.Create();
    private readonly byte[] _k1 = new byte[BlockSize];
    private readonly byte[] _k2 = new byte[BlockSize];
    private readonly byte[] _zero = new byte[BlockSize];

    public Ps3Cmac(ReadOnlySpan<byte> key)
    {
        _aes.Key = key.ToArray();

        Span<byte> l = stackalloc byte[BlockSize];

        _aes.EncryptEcb(_zero, l, PaddingMode.None);
        Double(l, _k1);
        Double(_k1, _k2);
    }

    public void ComputeHash(ReadOnlySpan<byte> data, Span<byte> mac)
    {
        int blocks = Math.Max(1, (data.Length + BlockSize - 1) / BlockSize);
        bool complete = data.Length > 0 && data.Length % BlockSize == 0;
        int prefix = (blocks - 1) * BlockSize;

        Span<byte> x = stackalloc byte[BlockSize];

        if (prefix > 0)
        {
            var chained = _aes.EncryptCbc(data[..prefix], _zero, PaddingMode.None);
            chained.AsSpan(chained.Length - BlockSize).CopyTo(x);
        }

        Span<byte> last = stackalloc byte[BlockSize];
        var tail = data[prefix..];

        if (complete)
        {
            for (int i = 0; i < BlockSize; i++)
                last[i] = (byte)(tail[i] ^ _k1[i]);
        }
        else
        {
            tail.CopyTo(last);
            last[tail.Length] = 0x80;

            for (int i = 0; i < BlockSize; i++)
                last[i] ^= _k2[i];
        }

        for (int i = 0; i < BlockSize; i++)
            last[i] ^= x[i];

        _aes.EncryptEcb(last, mac, PaddingMode.None);
    }

    public void Dispose() => _aes.Dispose();

    private static void Double(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        byte carry = 0;

        for (int i = BlockSize - 1; i >= 0; i--)
        {
            byte value = source[i];

            destination[i] = (byte)((value << 1) | carry);
            carry = (byte)(value >> 7);
        }

        if ((source[0] & 0x80) != 0)
            destination[BlockSize - 1] ^= 0x87;
    }
}
