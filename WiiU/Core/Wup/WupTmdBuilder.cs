using System.Buffers.Binary;
using System.Security.Cryptography;

namespace WiiU.Core.Wup;

internal static class WupTmdBuilder
{
    private const uint SignatureType = 0x00010004;
    private const int IssuerOffset = 0x140;
    private const int VersionOffset = 0x180;
    private const int SystemVersionOffset = 0x184;
    private const int TitleIdOffset = 0x18C;
    private const int TitleTypeOffset = 0x194;
    private const int GroupIdOffset = 0x198;
    private const int AppTypeOffset = 0x19A;
    private const int TitleVersionOffset = 0x1DC;
    private const int ContentCountOffset = 0x1DE;
    private const int InfoHashOffset = 0x1E4;
    private const int InfoTableOffset = 0x204;
    private const int InfoEntrySize = 0x24;
    private const int InfoEntryCount = 64;
    private const int ContentTableOffset = InfoTableOffset + InfoEntrySize * InfoEntryCount;
    private const int ContentEntrySize = 0x30;
    private const uint TitleType = 0x00000100;
    private const byte FormatVersion = 0x01;

    private static readonly byte[] Issuer = Convert.FromHexString("526F6F742D434130303030303030332D435030303030303030620000000000000000000000000000000000000000000000000000000000000000000000000000");

    public static byte[] Build(WupTitleInfo info, IReadOnlyList<WupPackContent> contents)
    {
        var data = new byte[ContentTableOffset + contents.Count * ContentEntrySize];
        Span<byte> span = data;

        BinaryPrimitives.WriteUInt32BigEndian(span, SignatureType);
        Issuer.CopyTo(span[IssuerOffset..]);
        span[VersionOffset] = FormatVersion;
        BinaryPrimitives.WriteUInt64BigEndian(span[SystemVersionOffset..], info.OsVersion);
        BinaryPrimitives.WriteUInt64BigEndian(span[TitleIdOffset..], info.TitleId);
        BinaryPrimitives.WriteUInt32BigEndian(span[TitleTypeOffset..], TitleType);
        BinaryPrimitives.WriteUInt16BigEndian(span[GroupIdOffset..], info.GroupId);
        BinaryPrimitives.WriteUInt32BigEndian(span[AppTypeOffset..], info.AppType);
        BinaryPrimitives.WriteUInt16BigEndian(span[TitleVersionOffset..], info.TitleVersion);
        BinaryPrimitives.WriteUInt16BigEndian(span[ContentCountOffset..], (ushort)contents.Count);

        Span<byte> contentTable = span[ContentTableOffset..];

        for (int i = 0; i < contents.Count; i++)
            WriteContent(contentTable.Slice(i * ContentEntrySize, ContentEntrySize), contents[i]);

        Span<byte> infoTable = span.Slice(InfoTableOffset, InfoEntrySize * InfoEntryCount);

        BinaryPrimitives.WriteUInt16BigEndian(infoTable[0x02..], (ushort)contents.Count);
        SHA256.HashData(contentTable, infoTable[0x04..]);
        SHA256.HashData(infoTable, span[InfoHashOffset..]);

        return data;
    }

    private static void WriteContent(Span<byte> entry, WupPackContent content)
    {
        BinaryPrimitives.WriteUInt32BigEndian(entry, content.Id);
        BinaryPrimitives.WriteUInt16BigEndian(entry[0x04..], content.Index);
        BinaryPrimitives.WriteUInt16BigEndian(entry[0x06..], content.Type);
        BinaryPrimitives.WriteUInt64BigEndian(entry[0x08..], content.StoredSize);
        content.Hash.CopyTo(entry[0x10..]);
    }
}