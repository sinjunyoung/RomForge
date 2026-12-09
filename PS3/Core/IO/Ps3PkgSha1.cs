using System.Buffers.Binary;
using System.Numerics;

namespace PS3.Core.IO;

internal static class Ps3PkgSha1
{
    public const int ScheduleSize = 80;

    private const uint InitialA = 0x67452301;
    private const uint InitialB = 0xEFCDAB89;
    private const uint InitialC = 0x98BADCFE;
    private const uint InitialD = 0x10325476;
    private const uint InitialE = 0xC3D2E1F0;
    private const int CounterHighIndex = 14;
    private const int CounterLowIndex = 15;
    private const int MessageBits = 512;

    private static readonly uint[] PaddingSchedule = CreatePaddingSchedule();

    public static void WriteKeystreamBlock(ReadOnlySpan<uint> prefix, ulong counter, Span<uint> schedule, Span<byte> destination)
    {
        prefix.CopyTo(schedule);
        schedule[prefix.Length..CounterHighIndex].Clear();
        schedule[CounterHighIndex] = (uint)(counter >> 32);
        schedule[CounterLowIndex] = (uint)counter;

        Expand(schedule);

        uint a = InitialA, b = InitialB, c = InitialC, d = InitialD, e = InitialE;

        Compress(schedule, ref a, ref b, ref c, ref d, ref e);
        Compress(PaddingSchedule, ref a, ref b, ref c, ref d, ref e);

        BinaryPrimitives.WriteUInt32BigEndian(destination, a);
        BinaryPrimitives.WriteUInt32BigEndian(destination[4..], b);
        BinaryPrimitives.WriteUInt32BigEndian(destination[8..], c);
        BinaryPrimitives.WriteUInt32BigEndian(destination[12..], d);
    }

    private static uint[] CreatePaddingSchedule()
    {
        var schedule = new uint[ScheduleSize];

        schedule[0] = 0x80000000;
        schedule[CounterLowIndex] = MessageBits;

        Expand(schedule);

        return schedule;
    }

    private static void Expand(Span<uint> w)
    {
        for (int t = 16; t < ScheduleSize; t++)
            w[t] = BitOperations.RotateLeft(w[t - 3] ^ w[t - 8] ^ w[t - 14] ^ w[t - 16], 1);
    }

    private static void Compress(ReadOnlySpan<uint> w, ref uint h0, ref uint h1, ref uint h2, ref uint h3, ref uint h4)
    {
        uint a = h0, b = h1, c = h2, d = h3, e = h4;

        for (int t = 0; t < 20; t++)
        {
            uint temp = BitOperations.RotateLeft(a, 5) + ((b & c) | (~b & d)) + e + 0x5A827999 + w[t];
            e = d; d = c; c = BitOperations.RotateLeft(b, 30); b = a; a = temp;
        }

        for (int t = 20; t < 40; t++)
        {
            uint temp = BitOperations.RotateLeft(a, 5) + (b ^ c ^ d) + e + 0x6ED9EBA1 + w[t];
            e = d; d = c; c = BitOperations.RotateLeft(b, 30); b = a; a = temp;
        }

        for (int t = 40; t < 60; t++)
        {
            uint temp = BitOperations.RotateLeft(a, 5) + ((b & c) | (b & d) | (c & d)) + e + 0x8F1BBCDC + w[t];
            e = d; d = c; c = BitOperations.RotateLeft(b, 30); b = a; a = temp;
        }

        for (int t = 60; t < 80; t++)
        {
            uint temp = BitOperations.RotateLeft(a, 5) + (b ^ c ^ d) + e + 0xCA62C1D6 + w[t];
            e = d; d = c; c = BitOperations.RotateLeft(b, 30); b = a; a = temp;
        }

        h0 += a; h1 += b; h2 += c; h3 += d; h4 += e;
    }
}
