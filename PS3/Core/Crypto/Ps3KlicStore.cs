using System.Text.RegularExpressions;

namespace PS3.Core.Crypto;

public static class Ps3KlicStore
{
    private const string FileName = "dev_klics.txt";

    private static readonly Regex KeyPattern = new("(?<![0-9A-Fa-f])[0-9A-Fa-f]{32}(?![0-9A-Fa-f])", RegexOptions.Compiled);

    private static readonly Lock Sync = new();

    private static IReadOnlyList<byte[]>? _cached;

    public static IReadOnlyList<byte[]> Candidates()
    {
        lock (Sync)
            return _cached ??= Load(Path.Combine(AppContext.BaseDirectory, FileName));
    }

    public static byte[]? Parse(string? text)
    {
        string value = text?.Trim() ?? string.Empty;

        return value.Length == 32 && value.All(char.IsAsciiHexDigit) ? Convert.FromHexString(value) : null;
    }

    private static List<byte[]> Load(string path)
    {
        if (!File.Exists(path))
            return [];

        var keys = new List<byte[]>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match match in KeyPattern.Matches(File.ReadAllText(path)))
        {
            if (seen.Add(match.Value))
                keys.Add(Convert.FromHexString(match.Value));
        }

        return keys;
    }
}