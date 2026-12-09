using Common.Localization;
using PS3.Core.Crypto;
using PS3.Core.Models;
using System.Buffers.Binary;
using System.Security.Cryptography;

namespace PS3.Core.Services;

public static class Ps3EdatDecryptor
{
    private const int AesBlock = 16;
    private const int Sha1Size = 20;

    public static void CopyTo(Stream source, Ps3EdatHeader header, byte[] key, Stream destination, Action<long>? onProgress)
    {
        int blockSize = (int)header.BlockSize;
        long total = header.TotalBlocks;
        bool inline = header.HasInlineMetadata;
        int metaSize = inline ? 0x20 : 0x10;
        int paddedMax = (blockSize + AesBlock - 1) & ~(AesBlock - 1);

        var table = inline ? null : ReadAt(source, Ps3EdatHeader.HeaderSize, checked((int)(total * metaSize)));
        var metaBuffer = new byte[0x20];
        var encrypted = new byte[paddedMax];
        var plain = new byte[paddedMax];
        var reference = new byte[Sha1Size];
        var counter = new byte[AesBlock];
        var derived = new byte[AesBlock];
        var hashSeed = new byte[AesBlock];
        var mac = new byte[Sha1Size];
        var iv = header.Version <= 1 ? new byte[AesBlock] : header.Digest;
        var seedPrefix = header.Version <= 1 ? new byte[12] : header.DevHash.AsSpan(0, 12).ToArray();

        using var master = Aes.Create();
        using var wrap = Aes.Create();
        using var blockAes = Aes.Create();

        master.Key = key;
        wrap.Key = header.Version == 4 ? Ps3EdatKeys.KeyWrap1 : Ps3EdatKeys.KeyWrap0;

        for (long index = 0; index < total; index++)
        {
            int length = blockSize;

            if (index == total - 1 && header.FileSize % blockSize != 0)
                length = (int)(header.FileSize % blockSize);

            int padded = (length + AesBlock - 1) & ~(AesBlock - 1);

            if (inline)
            {
                long position = Ps3EdatHeader.HeaderSize + index * (metaSize + (long)blockSize);

                ReadExactAt(source, position, metaBuffer, metaSize);
                ReadExactAt(source, position + metaSize, encrypted, padded);

                for (int i = 0; i < AesBlock; i++)
                    reference[i] = (byte)(metaBuffer[i] ^ metaBuffer[i + AesBlock]);

                Array.Copy(metaBuffer, AesBlock, reference, AesBlock, Sha1Size - AesBlock);
            }
            else
            {
                Array.Copy(table!, index * metaSize, reference, 0, AesBlock);
                ReadExactAt(source, Ps3EdatHeader.HeaderSize + total * metaSize + index * blockSize, encrypted, padded);
            }

            var block = encrypted.AsSpan(0, padded);

            if (header.IsDebug)
            {
                destination.Write(block[..length]);
                onProgress?.Invoke(length);
                continue;
            }

            seedPrefix.CopyTo(counter, 0);
            BinaryPrimitives.WriteInt32BigEndian(counter.AsSpan(12), (int)index);
            master.EncryptEcb(counter, derived, PaddingMode.None);

            if (header.HasHashKey)
                master.EncryptEcb(derived, hashSeed, PaddingMode.None);
            else
                derived.CopyTo(hashSeed, 0);

            var dataKey = derived;
            var hashKey = hashSeed;

            if (header.HasWrappedKey)
            {
                dataKey = wrap.DecryptEcb(derived, PaddingMode.None);
                hashKey = wrap.DecryptEcb(hashSeed, PaddingMode.None);
            }

            if (!VerifyBlock(header, hashKey, block, reference, mac))
                throw new InvalidDataException(Loc.S.ErrPs3EdatCorrupt);

            if (header.IsNoCrypto)
            {
                block[..length].CopyTo(plain);
            }
            else
            {
                blockAes.Key = dataKey;
                blockAes.DecryptCbc(block, iv, plain.AsSpan(0, padded), PaddingMode.None);
            }

            destination.Write(plain, 0, length);
            onProgress?.Invoke(length);
        }
    }

    private static bool VerifyBlock(Ps3EdatHeader header, byte[] hashKey, ReadOnlySpan<byte> block, ReadOnlySpan<byte> reference, byte[] mac)
    {
        if (!header.HasHashKey)
        {
            using var cmac = new Ps3Cmac(hashKey);

            cmac.ComputeHash(block, mac);

            return CryptographicOperations.FixedTimeEquals(mac.AsSpan(0, AesBlock), reference[..AesBlock]);
        }

        HMACSHA1.HashData(hashKey, block, mac);

        int compared = header.HasInlineMetadata ? Sha1Size : AesBlock;

        return CryptographicOperations.FixedTimeEquals(mac.AsSpan(0, compared), reference[..compared]);
    }

    private static byte[] ReadAt(Stream source, long position, int count)
    {
        var buffer = new byte[count];

        ReadExactAt(source, position, buffer, count);

        return buffer;
    }

    private static void ReadExactAt(Stream source, long position, byte[] buffer, int count)
    {
        source.Position = position;
        source.ReadExactly(buffer, 0, count);
    }
}
