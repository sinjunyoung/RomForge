using System.Buffers.Binary;
using System.Text;

namespace PS3.Core.Models;

public sealed record Ps3EdatHeader(int Version, int License, int Type, string ContentId, byte[] Digest, byte[] DevHash, uint Flags, uint BlockSize, long FileSize)
{
    public const int HeaderSize = 0x100;
    public const int DevHashInputSize = 0x60;

    private const uint Magic = 0x4E504400;
    private const uint CompressedFlag = 0x00000001;
    private const uint NoCryptoFlag = 0x00000002;
    private const uint WrappedKeyFlag = 0x00000008;
    private const uint HashKeyFlag = 0x00000010;
    private const uint InlineMetadataFlag = 0x00000020;
    private const uint SdatFlag = 0x01000000;
    private const uint DebugFlag = 0x80000000;
    private const uint MaxBlockSize = 0x1000000;
    private const int FreeLicense = 3;

    public bool IsCompressed => (Flags & CompressedFlag) != 0;

    public bool IsNoCrypto => (Flags & NoCryptoFlag) != 0;

    public bool HasWrappedKey => (Flags & WrappedKeyFlag) != 0;

    public bool HasHashKey => (Flags & HashKeyFlag) != 0;

    public bool HasInlineMetadata => (Flags & InlineMetadataFlag) != 0;

    public bool IsSdat => (Flags & SdatFlag) != 0;

    public bool IsDebug => (Flags & DebugFlag) != 0;

    public byte[] DevHashInput { get; private init; } = [];

    public bool IsFreeLicense => (License & FreeLicense) == FreeLicense;

    public bool NeedsRap => !IsDebug && !IsSdat && !IsFreeLicense;

    public long TotalBlocks => (FileSize + BlockSize - 1) / BlockSize;

    public bool IsSupported(long rawSize) => !IsCompressed && BlockSize > 0 && BlockSize <= MaxBlockSize && FileSize >= 0 && FileSize <= rawSize && TotalBlocks * 16 <= rawSize;

    public static Ps3EdatHeader? Parse(ReadOnlySpan<byte> data)
    {
        if (data.Length < 0x90 || BinaryPrimitives.ReadUInt32BigEndian(data) != Magic)
            return null;

        var contentId = data.Slice(0x10, 0x30);
        int end = contentId.IndexOf((byte)0);

        if (end >= 0)
            contentId = contentId[..end];

        return new Ps3EdatHeader(
            BinaryPrimitives.ReadInt32BigEndian(data[4..]),
            BinaryPrimitives.ReadInt32BigEndian(data[8..]),
            BinaryPrimitives.ReadInt32BigEndian(data[0xC..]),
            Encoding.ASCII.GetString(contentId),
            data.Slice(0x40, 16).ToArray(),
            data.Slice(0x60, 16).ToArray(),
            BinaryPrimitives.ReadUInt32BigEndian(data[0x80..]),
            BinaryPrimitives.ReadUInt32BigEndian(data[0x84..]),
            (long)BinaryPrimitives.ReadUInt64BigEndian(data[0x88..]))
        {
            DevHashInput = data[..DevHashInputSize].ToArray(),
        };
    }
}