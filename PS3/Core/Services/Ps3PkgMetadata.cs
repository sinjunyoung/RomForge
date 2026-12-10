using System.Buffers.Binary;

namespace PS3.Core.Services;

public static class Ps3PkgMetadata
{
    public const int PacketHeaderSize = 8;

    private const uint PackageFlagsPacket = 3;
    private const uint PatchPackageFlag = 0x10;

    public static bool IsPatchPackage(byte[]? metadata) => (ReadUInt32(metadata, PackageFlagsPacket) & PatchPackageFlag) != 0;

    public static uint ReadUInt32(byte[]? metadata, uint id)
    {
        if (metadata is null)
            return 0;

        int position = 0;

        while (position + PacketHeaderSize <= metadata.Length)
        {
            uint packetId = BinaryPrimitives.ReadUInt32BigEndian(metadata.AsSpan(position));
            int size = (int)BinaryPrimitives.ReadUInt32BigEndian(metadata.AsSpan(position + 4));

            if (size < 0)
                return 0;

            if (packetId == id && size == sizeof(uint) && position + PacketHeaderSize + size <= metadata.Length)
                return BinaryPrimitives.ReadUInt32BigEndian(metadata.AsSpan(position + PacketHeaderSize));

            position += PacketHeaderSize + size;
        }

        return 0;
    }
}