using System.Buffers.Binary;
using System.Text;

namespace PS3.Core.Models;

public sealed record Ps3PkgHeader(ushort Revision, ushort Type, uint MetadataOffset, uint MetadataCount, uint MetadataSize, uint ItemCount, long TotalSize, long DataOffset, long DataSize, string ContentId, byte[] Digest, byte[] DataIv)
{
    public const int Size = 0x80;

    private const uint Magic = 0x7F504B47;
    private const ushort RetailRevision = 0x8000;
    private const ushort DebugRevision = 0x0000;
    private const ushort Ps3Type = 1;
    private const ushort PspType = 2;
    private const int ContentIdOffset = 0x30;
    private const int ContentIdLength = 0x24;
    private const int DigestOffset = 0x60;
    private const int DataIvOffset = 0x70;
    private const int BlockLength = 16;

    public bool IsRetail => Revision == RetailRevision;

    public bool IsDebug => Revision == DebugRevision;

    public bool IsPs3 => Type == Ps3Type;

    public bool IsPsp => Type == PspType;

    public string TitleId => ContentId.Length >= 16 ? ContentId.Substring(7, 9) : ContentId;

    public static Ps3PkgHeader? Parse(ReadOnlySpan<byte> data)
    {
        if (data.Length < Size || BinaryPrimitives.ReadUInt32BigEndian(data) != Magic)
            return null;

        ulong totalSize = BinaryPrimitives.ReadUInt64BigEndian(data[0x18..]);
        ulong dataOffset = BinaryPrimitives.ReadUInt64BigEndian(data[0x20..]);
        ulong dataSize = BinaryPrimitives.ReadUInt64BigEndian(data[0x28..]);

        if (totalSize > long.MaxValue || dataOffset > long.MaxValue || dataSize > long.MaxValue)
            return null;

        string contentId = Encoding.ASCII.GetString(data.Slice(ContentIdOffset, ContentIdLength)).TrimEnd('\0');

        return new Ps3PkgHeader(
            BinaryPrimitives.ReadUInt16BigEndian(data[4..]), BinaryPrimitives.ReadUInt16BigEndian(data[6..]), BinaryPrimitives.ReadUInt32BigEndian(data[8..]), BinaryPrimitives.ReadUInt32BigEndian(data[0xC..]), BinaryPrimitives.ReadUInt32BigEndian(data[0x10..]), BinaryPrimitives.ReadUInt32BigEndian(data[0x14..]),
            (long)totalSize, (long)dataOffset, (long)dataSize, contentId, data.Slice(DigestOffset, BlockLength).ToArray(), data.Slice(DataIvOffset, BlockLength).ToArray());
    }
}