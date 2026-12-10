using System.Buffers.Binary;
using System.Security.Cryptography;

namespace WiiU.Core.Wup;

internal static class WupTicketBuilder
{
    private const int TicketSize = 0x350;
    private const uint SignatureType = 0x00010004;
    private const int SignatureOffset = 0x004;
    private const int SignatureSize = 0x100;
    private const int IssuerOffset = 0x140;
    private const int VersionOffset = 0x1BC;
    private const int TitleKeyOffset = 0x1BF;
    private const int TicketIdOffset = 0x1CF;
    private const int RandomTicketIdOffset = 0x1D2;
    private const int RandomTicketIdSize = 6;
    private const int TitleIdOffset = 0x1DC;
    private const int RightsOffset = 0x1E4;
    private const int ContentIndexOffset = 0x2A4;
    private const byte FormatVersion = 0x01;

    private static readonly byte[] Issuer = Convert.FromHexString("526F6F742D434130303030303030332D58533030303030303063000000000000");
    private static readonly byte[] TicketIdPrefix = Convert.FromHexString("000005");
    private static readonly byte[] Rights = Convert.FromHexString("00000011000000000000000000000005");
    private static readonly byte[] ContentIndex = Convert.FromHexString("00010014000000AC000000140001001400000000000000280000000100000084000000840003000000000000FFFFFF01");

    public static byte[] Build(ulong titleId, byte[] titleKey, byte[] commonKey)
    {
        var data = new byte[TicketSize];
        Span<byte> span = data;

        BinaryPrimitives.WriteUInt32BigEndian(span, SignatureType);
        RandomNumberGenerator.Fill(span.Slice(SignatureOffset, SignatureSize));
        Issuer.CopyTo(span[IssuerOffset..]);
        span[VersionOffset] = FormatVersion;
        EncryptTitleKey(titleId, titleKey, commonKey).CopyTo(span[TitleKeyOffset..]);
        TicketIdPrefix.CopyTo(span[TicketIdOffset..]);
        RandomNumberGenerator.Fill(span.Slice(RandomTicketIdOffset, RandomTicketIdSize));
        BinaryPrimitives.WriteUInt64BigEndian(span[TitleIdOffset..], titleId);
        Rights.CopyTo(span[RightsOffset..]);
        ContentIndex.CopyTo(span[ContentIndexOffset..]);

        return data;
    }

    private static byte[] EncryptTitleKey(ulong titleId, byte[] titleKey, byte[] commonKey)
    {
        var iv = new byte[16];

        BinaryPrimitives.WriteUInt64BigEndian(iv, titleId);

        using var aes = Aes.Create();

        aes.Key = commonKey;

        return aes.EncryptCbc(titleKey, iv, PaddingMode.None);
    }
}