namespace RomForge.Core.Services.Browser;

public sealed class HexRow(long offset, byte[] bytes)
{
    public const int BytesPerRow = 16;

    private const int HexWidth = BytesPerRow * 3 - 1;

    public long Offset { get; } = offset;

    public byte[] Bytes { get; } = bytes;

    public string OffsetText { get; } = offset.ToString("X8");

    public string HexText { get; } = string.Join(' ', bytes.Select(b => b.ToString("X2"))).PadRight(HexWidth);
}
