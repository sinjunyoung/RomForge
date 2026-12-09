using System.Security.Cryptography;

namespace PS3.Core.Crypto;

public static class Ps3Rap
{
    private const int KeySize = 16;
    private const int Rounds = 5;

    public static byte[] ToRifKey(ReadOnlySpan<byte> rap)
    {
        if (rap.Length != KeySize)
            throw new ArgumentException(null, nameof(rap));

        using var aes = Aes.Create();

        aes.Key = Ps3EdatKeys.RapKey;

        var key = aes.DecryptCbc(rap, new byte[KeySize], PaddingMode.None);
        var order = Ps3EdatKeys.RapPermutation;
        var xorA = Ps3EdatKeys.RapXorA;
        var subtract = Ps3EdatKeys.RapSubtract;

        for (int round = 0; round < Rounds; round++)
        {
            for (int i = 0; i < KeySize; i++)
            {
                int p = order[i];
                key[p] ^= xorA[p];
            }

            for (int i = KeySize - 1; i > 0; i--)
            {
                int p = order[i];
                key[p] ^= key[order[i - 1]];
            }

            int borrow = 0;

            for (int i = 0; i < KeySize; i++)
            {
                int p = order[i];
                int current = (key[p] - borrow) & 0xFF;
                int sub = subtract[p];

                if (borrow != 1 || current != 0xFF)
                    borrow = current < sub ? 1 : 0;

                key[p] = (byte)(current - sub);
            }
        }

        return key;
    }
}
