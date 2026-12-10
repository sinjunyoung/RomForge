using System.Buffers.Binary;

namespace WiiU.Core.Wup;

internal static class WupCertBuilder
{
    private const int CertSize = 0xA00;
    private const int NameOffsetFromIssuer = 0x40;

    private static readonly (int Offset, uint SignatureType, int IssuerOffset, string Issuer, string Name)[] Certificates =
    [
        (0x000, 0x00010003, 0x240, "526F6F74000000000000000000000000", "00000001434130303030303030330000"),
        (0x400, 0x00010004, 0x540, "526F6F742D4341303030303030303300", "00000001435030303030303030620000"),
        (0x700, 0x00010004, 0x840, "526F6F742D4341303030303030303300", "00000001585330303030303030630000"),
    ];

    public static byte[] Build()
    {
        var data = new byte[CertSize];
        Span<byte> span = data;

        foreach (var (offset, signatureType, issuerOffset, issuer, name) in Certificates)
        {
            BinaryPrimitives.WriteUInt32BigEndian(span[offset..], signatureType);
            Convert.FromHexString(issuer).CopyTo(span[issuerOffset..]);
            Convert.FromHexString(name).CopyTo(span[(issuerOffset + NameOffsetFromIssuer)..]);
        }

        return data;
    }
}