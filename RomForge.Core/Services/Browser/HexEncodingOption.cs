using System.Text;

namespace RomForge.Core.Services.Browser;

public sealed record HexEncodingOption(string Name, Encoding Encoding, bool IsAscii = false)
{
    public static IReadOnlyList<HexEncodingOption> All { get; } = Create();

    public static HexEncodingOption Default => All[1];

    public string Decode(byte[] bytes)
    {
        if (IsAscii)
            return string.Create(bytes.Length, bytes, static (span, source) =>
            {
                for (int i = 0; i < span.Length; i++)
                    span[i] = source[i] is >= 0x20 and < 0x7F ? (char)source[i] : '.';
            });

        string text = Encoding.GetString(bytes);
        var builder = new StringBuilder(text.Length);

        foreach (char c in text)
            builder.Append(char.IsControl(c) || c == '\uFFFD' ? '.' : c);

        return builder.ToString();
    }

    private static List<HexEncodingOption> Create()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

        return
        [
            new("ASCII", Encoding.ASCII, true),
            new("UTF-8", Encoding.UTF8),
            new("UTF-16 LE", Encoding.Unicode),
            new("UTF-16 BE", Encoding.BigEndianUnicode),
            new("Latin-1", Encoding.Latin1),
            new("Korean (CP949)", CodePage(949)),
            new("Japanese (Shift-JIS)", CodePage(932)),
            new("Chinese Simplified (GBK)", CodePage(936)),
            new("Chinese Traditional (Big5)", CodePage(950))
        ];
    }

    private static Encoding CodePage(int page) => Encoding.GetEncoding(page, EncoderFallback.ReplacementFallback, new DecoderReplacementFallback("\uFFFD"));
}
