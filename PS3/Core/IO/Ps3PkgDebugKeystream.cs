using System.Buffers.Binary;

namespace PS3.Core.IO;

public sealed class Ps3PkgDebugKeystream : IPs3PkgKeystream
{
    private const int BlockSize = 16;
    private const int ParallelThreshold = 8192;
    private const int MinBlocksPerPartition = 4096;

    private readonly uint[] _prefix = new uint[8];

    public Ps3PkgDebugKeystream(ReadOnlySpan<byte> qaDigest)
    {
        uint first = BinaryPrimitives.ReadUInt32BigEndian(qaDigest);
        uint second = BinaryPrimitives.ReadUInt32BigEndian(qaDigest[4..]);
        uint third = BinaryPrimitives.ReadUInt32BigEndian(qaDigest[8..]);
        uint fourth = BinaryPrimitives.ReadUInt32BigEndian(qaDigest[12..]);

        _prefix[0] = first;
        _prefix[1] = second;
        _prefix[2] = first;
        _prefix[3] = second;
        _prefix[4] = third;
        _prefix[5] = fourth;
        _prefix[6] = third;
        _prefix[7] = fourth;
    }

    public void Generate(long firstBlock, int blockCount, Memory<byte> destination)
    {
        int partitions = blockCount < ParallelThreshold ? 1 : Math.Min(Environment.ProcessorCount, blockCount / MinBlocksPerPartition);

        if (partitions <= 1)
        {
            Fill(firstBlock, 0, blockCount, destination.Span);

            return;
        }

        int perPartition = (blockCount + partitions - 1) / partitions;

        Parallel.For(0, partitions, partition =>
        {
            int start = partition * perPartition;
            int count = Math.Min(perPartition, blockCount - start);

            if (count > 0)
                Fill(firstBlock, start, count, destination.Span);
        });
    }

    public void Dispose() { }

    private void Fill(long firstBlock, int start, int count, Span<byte> destination)
    {
        Span<uint> schedule = stackalloc uint[Ps3PkgSha1.ScheduleSize];

        for (int i = start; i < start + count; i++)
            Ps3PkgSha1.WriteKeystreamBlock(_prefix, (ulong)(firstBlock + i), schedule, destination.Slice(i * BlockSize, BlockSize));
    }
}
