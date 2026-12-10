using PS3.Core.Models;

namespace PS3.Core.Crypto;

public static class Ps3EdatKeyResolver
{
    public static byte[]? Resolve(Ps3EdatHeader header, byte[]? rap)
    {
        if (header.IsSdat)
            return [.. header.DevHash.Zip(Ps3EdatKeys.SdatKey, (a, b) => (byte)(a ^ b))];

        if (header.IsDebug)
            return new byte[16];

        if (header.IsFreeLicense)
            return Ps3EdatKeys.FreeKlicensee;

        return rap is null ? null : Ps3Rap.ToRifKey(rap);
    }
}
