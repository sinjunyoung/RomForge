using PS3.Core.IO;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace PS3.Core.Crypto;

public static class Ps3SelfDecryptor
{
    private const uint Magic = 0x53434500;
    private const ushort DebugFlag = 0x8000;
    private const uint NpdrmProgramType = 8;
    private const uint NpdControlType = 3;
    private const int SceHeaderSize = 0x20;
    private const int MetadataInfoSize = 0x40;
    private const int MetadataHeaderSize = 0x20;
    private const int SectionHeaderSize = 0x30;
    private const int ControlHeaderSize = 0x10;
    private const int ElfHeaderSize = 0x40;
    private const int ProgramHeaderSize = 0x38;
    private const int KeySize = 16;
    private const byte Elf64Class = 2;
    private const uint ProgramSection = 2;
    private const uint EncryptedSection = 3;
    private const uint CompressedSection = 2;
    private const int FreeLicense = 3;
    private const int NpdLicenseOffset = 8;
    private const int NpdContentIdOffset = 0x10;
    private const int NpdContentIdLength = 0x30;

    public static bool IsSelf(ReadOnlySpan<byte> data) => data.Length >= SceHeaderSize && BinaryPrimitives.ReadUInt32BigEndian(data) == Magic;

    public static string? ReadContentId(byte[] self) => FindNpd(self) is { } npd ? npd.ContentId : null;

    public static byte[]? Decrypt(byte[] self, byte[]? rap, byte[]? klicensee = null)
    {
        try
        {
            return (klicensee is null ? null : TryDecrypt(self, rap, klicensee)) ?? TryDecrypt(self, rap, null);
        }
        catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException or InvalidDataException or CryptographicException or OverflowException)
        {
            return null;
        }
    }

    private static byte[]? TryDecrypt(byte[] self, byte[]? rap, byte[]? freeKlicensee)
    {
        if (!IsSelf(self))
            return null;

        ushort revision = BinaryPrimitives.ReadUInt16BigEndian(self.AsSpan(8));
        int metadataOffset = checked((int)BinaryPrimitives.ReadUInt32BigEndian(self.AsSpan(0xC)));
        int headerSize = checked((int)BinaryPrimitives.ReadUInt64BigEndian(self.AsSpan(0x10)));

        if ((revision & DebugFlag) != 0)
            return null;

        int programInfoOffset = ReadOffset(self, 0x28);
        int elfOffset = ReadOffset(self, 0x30);
        int phdrOffset = ReadOffset(self, 0x38);
        int shdrOffset = ReadOffset(self, 0x40);

        if (BinaryPrimitives.ReadUInt32BigEndian(self.AsSpan(programInfoOffset + 12)) != NpdrmProgramType || self[elfOffset + 4] != Elf64Class)
            return null;

        if (Ps3SelfKeys.FindNpdrm(revision) is not { } keyset || FindNpd(self) is not { } npd)
            return null;

        var klicensee = npd.License == FreeLicense ? freeKlicensee ?? Ps3EdatKeys.FreeKlicensee : rap is null ? null : Ps3Rap.ToRifKey(rap);

        if (klicensee is null)
            return null;

        int infoOffset = SceHeaderSize + metadataOffset;
        var info = DecryptInfo(self.AsSpan(infoOffset, MetadataInfoSize).ToArray(), klicensee, keyset.Erk, keyset.Riv);

        if (info[KeySize] != 0 || info[KeySize * 3] != 0)
            return null;

        var headers = self.AsSpan(infoOffset + MetadataInfoSize, headerSize - infoOffset - MetadataInfoSize).ToArray();

        ApplyCtr(headers, info.AsSpan(0, KeySize).ToArray(), info.AsSpan(KeySize * 2, KeySize).ToArray());

        int sectionCount = checked((int)BinaryPrimitives.ReadUInt32BigEndian(headers.AsSpan(0xC)));
        int keyCount = checked((int)BinaryPrimitives.ReadUInt32BigEndian(headers.AsSpan(0x10)));
        int keysOffset = MetadataHeaderSize + sectionCount * SectionHeaderSize;

        return BuildElf(self, headers, sectionCount, headers.AsSpan(keysOffset, keyCount * KeySize).ToArray(), elfOffset, phdrOffset, shdrOffset);
    }

    private static byte[] DecryptInfo(byte[] info, byte[] klicensee, byte[] erk, byte[] riv)
    {
        using var aes = Aes.Create();

        aes.Key = Ps3SelfKeys.NpKlicKey;

        var npdrmKey = aes.DecryptEcb(klicensee, PaddingMode.None);

        aes.Key = npdrmKey;
        info = aes.DecryptCbc(info, new byte[KeySize], PaddingMode.None);
        aes.Key = erk;

        return aes.DecryptCbc(info, riv, PaddingMode.None);
    }

    private static byte[] BuildElf(byte[] self, byte[] headers, int sectionCount, byte[] keys, int elfOffset, int phdrOffset, int shdrOffset)
    {
        var elfHeader = self.AsSpan(elfOffset, ElfHeaderSize);
        long programTable = (long)BinaryPrimitives.ReadUInt64BigEndian(elfHeader[0x20..]);
        long sectionTable = (long)BinaryPrimitives.ReadUInt64BigEndian(elfHeader[0x28..]);
        int programCount = BinaryPrimitives.ReadUInt16BigEndian(elfHeader[0x38..]);
        int sectionEntrySize = BinaryPrimitives.ReadUInt16BigEndian(elfHeader[0x3A..]);
        int sectionEntryCount = BinaryPrimitives.ReadUInt16BigEndian(elfHeader[0x3C..]);

        using var elf = new MemoryStream();

        elf.Write(elfHeader);

        for (int i = 0; i < sectionCount; i++)
        {
            var section = headers.AsSpan(MetadataHeaderSize + i * SectionHeaderSize, SectionHeaderSize);

            if (BinaryPrimitives.ReadUInt32BigEndian(section[0x10..]) != ProgramSection)
                continue;

            int dataOffset = checked((int)BinaryPrimitives.ReadUInt64BigEndian(section));
            int dataSize = checked((int)BinaryPrimitives.ReadUInt64BigEndian(section[8..]));
            int programIndex = checked((int)BinaryPrimitives.ReadUInt32BigEndian(section[0x14..]));
            uint encrypted = BinaryPrimitives.ReadUInt32BigEndian(section[0x20..]);
            int keyIndex = checked((int)BinaryPrimitives.ReadUInt32BigEndian(section[0x24..]));
            int ivIndex = checked((int)BinaryPrimitives.ReadUInt32BigEndian(section[0x28..]));
            uint compressed = BinaryPrimitives.ReadUInt32BigEndian(section[0x2C..]);
            var data = self.AsSpan(dataOffset, dataSize).ToArray();

            if (encrypted == EncryptedSection)
                ApplyCtr(data, keys.AsSpan(keyIndex * KeySize, KeySize).ToArray(), keys.AsSpan(ivIndex * KeySize, KeySize).ToArray());

            if (compressed == CompressedSection)
                data = Inflate(data);

            long programOffset = (long)BinaryPrimitives.ReadUInt64BigEndian(self.AsSpan(phdrOffset + programIndex * ProgramHeaderSize + 8));

            Put(elf, programOffset, data);
        }

        if (shdrOffset != 0)
            Put(elf, sectionTable, self.AsSpan(shdrOffset, sectionEntryCount * sectionEntrySize));

        Put(elf, programTable, self.AsSpan(phdrOffset, programCount * ProgramHeaderSize));

        return elf.ToArray();
    }

    private static (int License, string ContentId)? FindNpd(byte[] self)
    {
        int offset = ReadOffset(self, 0x58);
        long end = offset + (long)BinaryPrimitives.ReadUInt64BigEndian(self.AsSpan(0x60));

        while (offset + ControlHeaderSize <= end && offset + ControlHeaderSize <= self.Length)
        {
            uint type = BinaryPrimitives.ReadUInt32BigEndian(self.AsSpan(offset));
            int size = checked((int)BinaryPrimitives.ReadUInt32BigEndian(self.AsSpan(offset + 4)));

            if (size <= 0)
                return null;

            if (type == NpdControlType)
            {
                var npd = self.AsSpan(offset + ControlHeaderSize, size - ControlHeaderSize);
                var contentId = npd.Slice(NpdContentIdOffset, NpdContentIdLength);
                int zero = contentId.IndexOf((byte)0);

                return (BinaryPrimitives.ReadInt32BigEndian(npd[NpdLicenseOffset..]), Encoding.ASCII.GetString(zero >= 0 ? contentId[..zero] : contentId));
            }

            offset += size;
        }

        return null;
    }

    private static void ApplyCtr(byte[] data, byte[] key, byte[] iv)
    {
        int blocks = (data.Length + KeySize - 1) / KeySize;
        var stream = new byte[blocks * KeySize];

        using (var keystream = new Ps3PkgAesKeystream(key, iv))
            keystream.Generate(0, blocks, stream);

        Ps3PkgXor.Apply(data, stream.AsSpan(0, data.Length));
    }

    private static byte[] Inflate(byte[] data)
    {
        using var input = new ZLibStream(new MemoryStream(data), CompressionMode.Decompress);
        using var output = new MemoryStream();

        input.CopyTo(output);

        return output.ToArray();
    }

    private static void Put(MemoryStream elf, long offset, ReadOnlySpan<byte> data)
    {
        if (elf.Length < offset)
            elf.SetLength(offset);

        elf.Position = offset;
        elf.Write(data);
    }

    private static int ReadOffset(byte[] self, int position) => checked((int)BinaryPrimitives.ReadUInt64BigEndian(self.AsSpan(position)));
}