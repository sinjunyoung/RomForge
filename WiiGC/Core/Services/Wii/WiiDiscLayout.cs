using System.Buffers.Binary;
using Common.Localization;
using WiiGC.Core.Interfaces;
using WiiGC.Core.Models.Wii;

namespace WiiGC.Core.Services.Wii;

internal sealed class WiiDiscLayout
{
    private const int MaximumCertSize = 0x100000;

    public required PartitionSpec Target { get; init; }

    public required byte[] Disc { get; init; }

    public required byte[] Boot { get; init; }

    public required byte[] Bi2 { get; init; }

    public required byte[] Apploader { get; init; }

    public required long DolOffset { get; init; }

    public required long DolSize { get; init; }

    public required byte[] Partition { get; init; }

    public required byte[] Tmd { get; init; }

    public required byte[] Cert { get; init; }

    public required IReadOnlyList<FileEntry> Files { get; init; }

    public static PartitionSpec FindTarget(IRvzInputSource input)
    {
        var target = IsoRebuilder.FindTargets(input, IsoRebuilder.ReadSpecs(input)).FirstOrDefault() ?? throw new InvalidDataException(Loc.S.ErrGamePartitionNotFound);

        if (target.ContainerOffset < FolderLayout.DiscHeadSize)
            throw new InvalidDataException(Loc.S.ErrUnsupportedWiiPartitionLayout);

        return target;
    }

    public static WiiDiscLayout Read(IRvzInputSource input, PartitionReader reader, PartitionSpec target)
    {
        byte[] boot = new byte[FolderLayout.BootSize];

        reader.Read(0, boot);

        long dolOffset = LayoutBuilder.ReadOffset(boot, 0x420);

        if (dolOffset < FolderLayout.ApploaderOffset + 0x20 || dolOffset > LayoutBuilder.MaximumHeaderSize || dolOffset + Dol.HeaderSize > reader.Length)
            throw new InvalidDataException(Loc.S.ErrWiiPartitionBootInfoInvalid);

        byte[] bi2 = new byte[FolderLayout.Bi2Size];

        reader.Read(FolderLayout.BootSize, bi2);

        byte[] apploaderHeader = new byte[0x20];

        reader.Read(FolderLayout.ApploaderOffset, apploaderHeader);

        long apploaderSize = 0x20 + (long)BinaryPrimitives.ReadUInt32BigEndian(apploaderHeader.AsSpan(0x14)) + BinaryPrimitives.ReadUInt32BigEndian(apploaderHeader.AsSpan(0x18));

        if (FolderLayout.ApploaderOffset + apploaderSize > dolOffset)
            throw new InvalidDataException(Loc.S.ErrApploaderSizeInvalid);

        byte[] apploader = new byte[apploaderSize];

        reader.Read(FolderLayout.ApploaderOffset, apploader);

        byte[] dolHeader = new byte[Dol.HeaderSize];

        reader.Read(dolOffset, dolHeader);

        long dolSize = Dol.GetSize(dolHeader);

        if (dolOffset + dolSize > reader.Length)
            throw new InvalidDataException(Loc.S.ErrDolSizeInvalid);

        var partitionHeader = PartitionHeader.Read(input, target.ContainerOffset);
        byte[] partition = new byte[FolderLayout.PartitionHeaderSize];

        input.Read(target.ContainerOffset, partition);

        int certSize = (int)BinaryPrimitives.ReadUInt32BigEndian(partition.AsSpan(0x2AC));
        long certOffset = target.ContainerOffset + ((long)BinaryPrimitives.ReadUInt32BigEndian(partition.AsSpan(0x2B0)) << 2);

        if (certSize < 0 || certSize > MaximumCertSize || certOffset + certSize > input.Length)
            throw new InvalidDataException(Loc.S.ErrWiiPartitionCertOffsetInvalid);

        byte[] tmd = new byte[partitionHeader.TmdSize];

        input.Read(partitionHeader.TmdOffset, tmd);

        byte[] cert = new byte[certSize];

        input.Read(certOffset, cert);

        byte[] disc = new byte[FolderLayout.DiscHeadSize];

        input.Read(0, disc);

        return new WiiDiscLayout
        {
            Target = target,
            Disc = disc,
            Boot = boot,
            Bi2 = bi2,
            Apploader = apploader,
            DolOffset = dolOffset,
            DolSize = dolSize,
            Partition = partition,
            Tmd = tmd,
            Cert = cert,
            Files = FileSystem.Read(reader).Files
        };
    }
}
