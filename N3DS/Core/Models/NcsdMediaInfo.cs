namespace N3DS.Core.Models;

public static class NcsdMediaInfo
{
    private const long Megabyte = 1024 * 1024;

    private static readonly (long mediaSize, long card1Unused, long card2Unused)[] Table =
    [
        (128 * Megabyte, 2621440, 0),
        (256 * Megabyte, 5242880, 0),
        (512 * Megabyte, 10485760, 37224448),
        (1024 * Megabyte, 73924608, 73924608),
        (2048 * Megabyte, 147324928, 147324928),
        (4096 * Megabyte, 294649856, 294649856),
        (8192 * Megabyte, 587202560, 587202560),
    ];

    public static bool TryGetUnusedSize(long mediaSize, bool isCard2, out long unusedSize)
    {
        unusedSize = 0;

        foreach (var entry in Table)
        {
            if (entry.mediaSize != mediaSize)
                continue;

            unusedSize = isCard2 ? entry.card2Unused : entry.card1Unused;

            return unusedSize > 0;
        }

        return false;
    }

    public static long SelectMediaSize(long requiredSize, bool isCard2, long preferredSize)
    {
        long selected = 0;

        foreach (var entry in Table)
        {
            if (entry.mediaSize < preferredSize || !TryGetUnusedSize(entry.mediaSize, isCard2, out long unusedSize))
                continue;

            selected = entry.mediaSize;

            if (entry.mediaSize - unusedSize >= requiredSize)
                return selected;
        }

        return selected == 0 ? preferredSize : selected;
    }
}