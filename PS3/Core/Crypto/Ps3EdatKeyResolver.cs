using PS3.Core.Models;
using System.Security.Cryptography;

namespace PS3.Core.Crypto;

public static class Ps3EdatKeyResolver
{
    private const int KeySize = 16;

    public static byte[]? Resolve(Ps3EdatHeader header, byte[]? rap, byte[]? klicensee = null)
    {
        if (header.IsSdat)
            return [.. header.DevHash.Zip(Ps3EdatKeys.SdatKey, (a, b) => (byte)(a ^ b))];

        if (header.IsDebug)
            return new byte[KeySize];

        if (header.IsFreeLicense)
            return klicensee is not null && IsValidDevKlicensee(header, klicensee) ? klicensee : FindDevKlicensee(header);

        return rap is null ? null : Ps3Rap.ToRifKey(rap);
    }

    public static bool IsValidDevKlicensee(Ps3EdatHeader header, byte[] klicensee)
    {
        if (header.DevHashInput.Length != Ps3EdatHeader.DevHashInputSize || klicensee.Length != KeySize)
            return false;

        var key = new byte[KeySize];
        var mac = new byte[KeySize];

        for (int i = 0; i < KeySize; i++)
            key[i] = (byte)(klicensee[i] ^ Ps3EdatKeys.NpOmacKey2[i]);

        using var cmac = new Ps3Cmac(key);

        cmac.ComputeHash(header.DevHashInput, mac);

        return CryptographicOperations.FixedTimeEquals(mac, header.DevHash);
    }

    private static byte[]? FindDevKlicensee(Ps3EdatHeader header) => Ps3KlicStore.Candidates().Prepend(Ps3EdatKeys.FreeKlicensee).FirstOrDefault(k => IsValidDevKlicensee(header, k));
}