using N3DS.Core.Interfaces;
using System.Buffers.Binary;

namespace N3DS.Core.Models;

public sealed record NcsdCardInfo(bool IsCard2, long MediaSize, long SaveSize, long WritableStart = 0)
{
    private const byte MediaTypeCard2 = 2;
    private const long Card2MinSaveSize = 1024 * 1024;

    public static NcsdCardInfo Default { get; } = new(false, 0, 0);

    public static NcsdCardInfo From(INcsdSource source) => source.CardInfo ?? (source is IInstallSource install ? FromSaveSize(install.TmdHeader.SaveSize) : Default);

    public static NcsdCardInfo FromSaveSize(long saveSize) => new(saveSize >= Card2MinSaveSize, 0, saveSize);

    public static NcsdCardInfo FromNcsdHeader(ReadOnlySpan<byte> ncsdHeader, long fallbackSaveSize)
    {
        long blockSize = 1L << (ncsdHeader[0x8E] + 9);
        long mediaSize = BinaryPrimitives.ReadUInt32LittleEndian(ncsdHeader[0x04..]) * blockSize;

        if (ncsdHeader[0x8D] != MediaTypeCard2)
            return new NcsdCardInfo(false, mediaSize, 0);

        long writableStart = BinaryPrimitives.ReadUInt32LittleEndian(ncsdHeader[0x100..]) * blockSize;
        long saveSize = NcsdMediaInfo.TryGetUnusedSize(mediaSize, true, out long unusedSize) ? mediaSize - unusedSize - writableStart : fallbackSaveSize;

        return new NcsdCardInfo(true, mediaSize, Math.Max(0, saveSize), writableStart);
    }
}