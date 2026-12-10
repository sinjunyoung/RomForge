using System.Buffers.Binary;
using System.Security.Cryptography;

namespace WiiU.Core.Wup;

internal sealed class WupUnhashedContentWriter(byte[] titleKey)
{
    private const int SectorSize = 0x8000;
    private const int ChunkSize = SectorSize * 32;
    private const int AesBlockSize = 16;

    private readonly byte[] _plain = new byte[ChunkSize];
    private readonly byte[] _cipher = new byte[ChunkSize];

    public void Write(Stream source, long dataSize, WupPackContent content, Stream output, Action<long>? onData, CancellationToken ct)
    {
        long storedSize = Math.Max((dataSize + SectorSize - 1) / SectorSize * SectorSize, SectorSize);
        var iv = new byte[AesBlockSize];

        BinaryPrimitives.WriteUInt16BigEndian(iv, content.Index);

        using var aes = Aes.Create();
        using var sha1 = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);

        aes.Key = titleKey;

        long remaining = storedSize;

        while (remaining > 0)
        {
            ct.ThrowIfCancellationRequested();

            int chunk = (int)Math.Min(ChunkSize, remaining);
            Span<byte> plain = _plain.AsSpan(0, chunk);
            Span<byte> cipher = _cipher.AsSpan(0, chunk);
            int read = source.ReadAtLeast(plain, chunk, throwOnEndOfStream: false);

            plain[read..].Clear();
            sha1.AppendData(plain);
            aes.EncryptCbc(plain, iv, cipher, PaddingMode.None);
            cipher[^AesBlockSize..].CopyTo(iv);
            output.Write(cipher);

            remaining -= chunk;

            if (read > 0)
                onData?.Invoke(read);
        }

        content.StoredSize = (ulong)storedSize;
        content.Hash = sha1.GetHashAndReset();
    }
}