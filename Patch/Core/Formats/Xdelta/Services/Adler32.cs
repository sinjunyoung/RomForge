using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace Patch.Core.Formats.Xdelta.Services;

public static class Adler32
{
    private const uint Base = 65521;
    private const int NMax = 5552;
    private const int VectorBlock = 32;
    private const int VectorChunk = NMax / VectorBlock * VectorBlock;

    public static uint Compute(uint adler, ReadOnlySpan<byte> buf)
    {
        uint s1 = adler & 0xffff;
        uint s2 = (adler >> 16) & 0xffff;

        if (Avx2.IsSupported && buf.Length >= VectorBlock)
            buf = buf.Slice(ComputeAvx2(buf, ref s1, ref s2));

        ComputeScalar(buf, ref s1, ref s2);

        return (s2 << 16) | s1;
    }

    private static void ComputeScalar(ReadOnlySpan<byte> buf, ref uint s1, ref uint s2)
    {
        ref byte p = ref MemoryMarshal.GetReference(buf);
        int len = buf.Length;
        int offset = 0;

        while (len > 0)
        {
            int k = len < NMax ? len : NMax;

            len -= k;

            while (k >= 8)
            {
                s1 += Unsafe.Add(ref p, offset); s2 += s1;
                s1 += Unsafe.Add(ref p, offset + 1); s2 += s1;
                s1 += Unsafe.Add(ref p, offset + 2); s2 += s1;
                s1 += Unsafe.Add(ref p, offset + 3); s2 += s1;
                s1 += Unsafe.Add(ref p, offset + 4); s2 += s1;
                s1 += Unsafe.Add(ref p, offset + 5); s2 += s1;
                s1 += Unsafe.Add(ref p, offset + 6); s2 += s1;
                s1 += Unsafe.Add(ref p, offset + 7); s2 += s1;
                offset += 8;
                k -= 8;
            }

            while (k > 0)
            {
                s1 += Unsafe.Add(ref p, offset++);
                s2 += s1;
                k--;
            }

            s1 %= Base;
            s2 %= Base;
        }
    }

    private static int ComputeAvx2(ReadOnlySpan<byte> buf, ref uint s1, ref uint s2)
    {
        var weights = Vector256.Create((sbyte)32, 31, 30, 29, 28, 27, 26, 25, 24, 23, 22, 21, 20, 19, 18, 17, 16, 15, 14, 13, 12, 11, 10, 9, 8, 7, 6, 5, 4, 3, 2, 1);
        var ones = Vector256.Create((short)1);
        ref byte p = ref MemoryMarshal.GetReference(buf);
        int offset = 0;
        int blocks = buf.Length / VectorBlock;

        while (blocks > 0)
        {
            int n = Math.Min(blocks, VectorChunk / VectorBlock);

            blocks -= n;

            var vs1 = Vector256.CreateScalar(s1);
            var vs2 = Vector256.CreateScalar(s2);
            var vps = Vector256<uint>.Zero;

            for (int i = 0; i < n; i++)
            {
                var v = Vector256.LoadUnsafe(ref p, (nuint)offset);

                vps = Avx2.Add(vps, vs1);
                vs1 = Avx2.Add(vs1, Avx2.SumAbsoluteDifferences(v, Vector256<byte>.Zero).AsUInt32());

                var mad = Avx2.MultiplyAddAdjacent(v, weights);

                vs2 = Avx2.Add(vs2, Avx2.MultiplyAddAdjacent(mad, ones).AsUInt32());
                offset += VectorBlock;
            }

            vs2 = Avx2.Add(vs2, Avx2.ShiftLeftLogical(vps, 5));

            s1 = Vector256.Sum(vs1) % Base;
            s2 = Vector256.Sum(vs2) % Base;
        }

        return offset;
    }
}
