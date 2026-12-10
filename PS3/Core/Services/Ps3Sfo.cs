using System.Buffers.Binary;
using System.Text;

namespace PS3.Core.Services;

public static class Ps3Sfo
{
    private const uint Magic = 0x46535000;
    private const int HeaderLength = 20;
    private const int EntryLength = 16;

    public static string? ReadString(ReadOnlySpan<byte> data, string key)
    {
        if (!TryFind(data, key, out var field))
            return null;

        var value = data.Slice(field.ValueStart, field.Length);
        int end = value.IndexOf((byte)0);

        return Encoding.UTF8.GetString(end < 0 ? value : value[..end]);
    }

    public static byte[]? CopyStrings(byte[] target, byte[] source, IReadOnlyList<string> keys)
    {
        byte[]? result = null;

        foreach (string key in keys)
        {
            string? value = ReadString(source, key);

            if (value is null || !TryFind(result ?? target, key, out var field))
                continue;

            var bytes = Encoding.UTF8.GetBytes(value);

            if (bytes.Length + 1 > field.MaxLength || ReadString(result ?? target, key) == value)
                continue;

            result ??= (byte[])target.Clone();

            Array.Clear(result, field.ValueStart, field.MaxLength);
            bytes.CopyTo(result, field.ValueStart);
            BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(field.EntryOffset + 4), (uint)bytes.Length + 1);
        }

        return result;
    }

    private static bool TryFind(ReadOnlySpan<byte> data, string key, out Field field)
    {
        field = default;

        if (data.Length < HeaderLength || BinaryPrimitives.ReadUInt32LittleEndian(data) != Magic)
            return false;

        uint keyTable = BinaryPrimitives.ReadUInt32LittleEndian(data[8..]);
        uint dataTable = BinaryPrimitives.ReadUInt32LittleEndian(data[12..]);
        uint count = BinaryPrimitives.ReadUInt32LittleEndian(data[16..]);

        for (int i = 0; i < count; i++)
        {
            int entry = HeaderLength + i * EntryLength;

            if (entry + EntryLength > data.Length)
                break;

            int keyOffset = BinaryPrimitives.ReadUInt16LittleEndian(data[entry..]);
            uint length = BinaryPrimitives.ReadUInt32LittleEndian(data[(entry + 4)..]);
            uint maxLength = BinaryPrimitives.ReadUInt32LittleEndian(data[(entry + 8)..]);
            uint dataOffset = BinaryPrimitives.ReadUInt32LittleEndian(data[(entry + 12)..]);

            long keyStart = keyTable + keyOffset;

            if (keyStart >= data.Length)
                continue;

            var keySpan = data[(int)keyStart..];
            int keyEnd = keySpan.IndexOf((byte)0);

            if (keyEnd < 0 || !Encoding.ASCII.GetString(keySpan[..keyEnd]).Equals(key, StringComparison.Ordinal))
                continue;

            long valueStart = dataTable + dataOffset;

            if (valueStart + Math.Max(length, maxLength) > data.Length)
                return false;

            field = new Field(entry, (int)valueStart, (int)length, (int)maxLength);

            return true;
        }

        return false;
    }

    private readonly record struct Field(int EntryOffset, int ValueStart, int Length, int MaxLength);
}