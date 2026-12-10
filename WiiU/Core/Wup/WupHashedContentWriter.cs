using System.Security.Cryptography;

namespace WiiU.Core.Wup;

internal sealed class WupHashedContentWriter(byte[] titleKey)
{
    private const int BlockSize = 0x10000;
    private const int HashAreaSize = 0x400;
    private const int BlockDataSize = BlockSize - HashAreaSize;
    private const int HashSize = 20;
    private const int HashesPerTable = 16;
    private const int HashTableSize = HashSize * HashesPerTable;
    private const int BlocksPerH1 = HashesPerTable;
    private const int BlocksPerH2 = BlocksPerH1 * HashesPerTable;
    private const int BlocksPerH3 = BlocksPerH2 * HashesPerTable;
    private const int H1TableOffset = HashTableSize;
    private const int H2TableOffset = HashTableSize * 2;
    private const int AesBlockSize = 16;
    private const int BatchBlocks = 256;

    private static readonly byte[] ZeroIv = new byte[AesBlockSize];

    private readonly List<byte[]> _plainBlocks = [];
    private readonly byte[] _h0 = new byte[BlocksPerH3 * HashSize];
    private readonly byte[] _h1 = new byte[BlocksPerH3 / BlocksPerH1 * HashSize];
    private readonly byte[] _h2 = new byte[HashTableSize];
    private byte[]? _batch;

    public byte[] Write(Stream source, long dataSize, WupPackContent content, Stream output, Action<long>? onData, CancellationToken ct)
    {
        long blockCount = Math.Max(1, (dataSize + BlockDataSize - 1) / BlockDataSize);
        int groupCount = (int)((blockCount + BlocksPerH3 - 1) / BlocksPerH3);
        var h3 = new byte[groupCount * HashSize];
        var options = new ParallelOptions { CancellationToken = ct };

        for (int group = 0; group < groupCount; group++)
        {
            int count = (int)Math.Min(BlocksPerH3, blockCount - (long)group * BlocksPerH3);

            ReadGroup(source, count, onData, ct);
            HashGroup(count, h3.AsSpan(group * HashSize, HashSize), options);
            EncryptGroup(count, output, options, ct);
        }

        content.StoredSize = (ulong)(blockCount * BlockSize);
        content.Hash = SHA1.HashData(h3);

        return h3;
    }

    private void ReadGroup(Stream source, int count, Action<long>? onData, CancellationToken ct)
    {
        while (_plainBlocks.Count < count)
            _plainBlocks.Add(new byte[BlockDataSize]);

        for (int block = 0; block < count; block++)
        {
            ct.ThrowIfCancellationRequested();

            byte[] plain = _plainBlocks[block];
            int read = source.ReadAtLeast(plain, BlockDataSize, throwOnEndOfStream: false);

            plain.AsSpan(read).Clear();

            if (read > 0)
                onData?.Invoke(read);
        }
    }

    private void HashGroup(int count, Span<byte> h3, ParallelOptions options)
    {
        Array.Clear(_h0);
        Array.Clear(_h1);
        Array.Clear(_h2);

        Parallel.For(0, count, options, block => SHA1.HashData(_plainBlocks[block], _h0.AsSpan(block * HashSize, HashSize)));

        HashTables(_h0, _h1, (count + BlocksPerH1 - 1) / BlocksPerH1);
        HashTables(_h1, _h2, (count + BlocksPerH2 - 1) / BlocksPerH2);
        SHA1.HashData(_h2, h3);
    }

    private static void HashTables(byte[] source, byte[] destination, int tableCount)
    {
        for (int table = 0; table < tableCount; table++)
            SHA1.HashData(source.AsSpan(table * HashTableSize, HashTableSize), destination.AsSpan(table * HashSize, HashSize));
    }

    private void EncryptGroup(int count, Stream output, ParallelOptions options, CancellationToken ct)
    {
        byte[] batch = _batch ??= new byte[BatchBlocks * BlockSize];

        for (int start = 0; start < count; start += BatchBlocks)
        {
            ct.ThrowIfCancellationRequested();

            int first = start;
            int batchCount = Math.Min(BatchBlocks, count - first);

            Parallel.For(0, batchCount, options, CreateAes, (index, _, aes) =>
            {
                EncryptBlock(aes, first + index, batch.AsSpan(index * BlockSize, BlockSize));
                return aes;
            }, aes => aes.Dispose());

            output.Write(batch, 0, batchCount * BlockSize);
        }
    }

    private Aes CreateAes()
    {
        var aes = Aes.Create();

        aes.Key = titleKey;

        return aes;
    }

    private void EncryptBlock(Aes aes, int block, Span<byte> destination)
    {
        Span<byte> hashArea = stackalloc byte[HashAreaSize];

        hashArea.Clear();
        _h0.AsSpan(block / BlocksPerH1 * HashTableSize, HashTableSize).CopyTo(hashArea);
        _h1.AsSpan(block / BlocksPerH2 * HashTableSize, HashTableSize).CopyTo(hashArea[H1TableOffset..]);
        _h2.AsSpan().CopyTo(hashArea[H2TableOffset..]);

        aes.EncryptCbc(hashArea, ZeroIv, destination[..HashAreaSize], PaddingMode.None);
        aes.EncryptCbc(_plainBlocks[block], _h0.AsSpan(block * HashSize, AesBlockSize), destination[HashAreaSize..], PaddingMode.None);
    }
}