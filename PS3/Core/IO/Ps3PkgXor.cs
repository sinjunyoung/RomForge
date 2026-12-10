using System.Numerics;

namespace PS3.Core.IO;

internal static class Ps3PkgXor
{
    public static void Apply(Span<byte> data, ReadOnlySpan<byte> key)
    {
        int i = 0;

        if (Vector.IsHardwareAccelerated)
        {
            int width = Vector<byte>.Count;

            for (; i <= data.Length - width; i += width)
                (new Vector<byte>(data[i..]) ^ new Vector<byte>(key[i..])).CopyTo(data[i..]);
        }

        for (; i < data.Length; i++)
            data[i] ^= key[i];
    }
}