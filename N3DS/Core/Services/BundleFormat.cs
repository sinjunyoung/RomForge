using System.Globalization;
using System.Text;

namespace N3DS.Core.Services;

public static class BundleFormat
{
    public const string MetadataEntryName = "metadata";
    public const string CciBundleExtension = ".bcci";
    public const string CiaBundleExtension = ".bcia";
    public const int MaxSourceCount = 49;
    public const int MaxEntryNameBytes = 99;
    public const int BlockSize = 512;

    public static readonly HashSet<string> BundleExtensions = [".bcci", ".bcia", ".bcxi"];

    public static readonly HashSet<string> SourceExtensions = [".3ds", ".cci", ".zcci", ".cia"];

    public static bool IsBundleExtension(string path) => BundleExtensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    public static bool IsSourceExtension(string path) => SourceExtensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    public static bool IsCia(string path) => Path.GetExtension(path).Equals(".cia", StringComparison.OrdinalIgnoreCase);

    public static string ResolveBundleExtension(string mainPath) => IsCia(mainPath) ? CiaBundleExtension : CciBundleExtension;

    public static string Sanitize(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        var sb = new StringBuilder(text.Length);

        foreach (char c in text)
            sb.Append(c < 0x20 || c == 0x7F || "/\\:*?\"<>|".Contains(c) ? '_' : c);

        return sb.ToString().Trim();
    }

    public static string BuildEntryName(string titleId, string? title, string extension, ISet<string> used)
    {
        string name = titleId.ToUpperInvariant();
        string cleaned = Sanitize(title);

        if (cleaned.Equals(titleId, StringComparison.OrdinalIgnoreCase))
            cleaned = string.Empty;

        if (cleaned.Length > 0)
        {
            cleaned = TruncateUtf8(cleaned, MaxEntryNameBytes - (name.Length + 3 + extension.Length + 5));

            if (cleaned.Length > 0)
                name = $"{name} - {cleaned}";
        }

        string candidate = name + extension;

        for (int i = 1; !used.Add(candidate); i++)
            candidate = $"{name} ({i}){extension}";

        return candidate;
    }

    public static byte[] BuildMetadata(string mainEntryName, DateTime utcNow)
    {
        using var ms = new MemoryStream();

        ms.WriteByte(1);

        WriteItem(ms, "mainfile", mainEntryName);
        WriteItem(ms, "bundler", "RomForge");
        WriteItem(ms, "date", utcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));

        ms.Write(new byte[4]);

        return ms.ToArray();
    }

    private static void WriteItem(MemoryStream ms, string name, string value)
    {
        byte[] nameBytes = Encoding.UTF8.GetBytes(name);
        byte[] data = Encoding.UTF8.GetBytes(value);

        ms.WriteByte(1);
        ms.WriteByte((byte)nameBytes.Length);
        ms.WriteByte((byte)(data.Length & 0xFF));
        ms.WriteByte((byte)(data.Length >> 8));
        ms.Write(nameBytes);
        ms.Write(data);
    }

    private static string TruncateUtf8(string text, int maxBytes)
    {
        if (maxBytes <= 0)
            return string.Empty;

        if (Encoding.UTF8.GetByteCount(text) <= maxBytes)
            return text;

        var sb = new StringBuilder();
        int bytes = 0;

        foreach (var rune in text.EnumerateRunes())
        {
            int length = rune.Utf8SequenceLength;

            if (bytes + length > maxBytes)
                break;

            sb.Append(rune.ToString());
            bytes += length;
        }

        return sb.ToString().TrimEnd();
    }
}
