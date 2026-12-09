namespace RomForge.Core.Services;

public static class NpsCatalogText
{
    public static string Compact(string value) => string.Concat(value.Where(char.IsLetterOrDigit));

    public static bool Contains(string source, string keyword, string compactKeyword)
    {
        if (string.IsNullOrEmpty(source))
            return false;

        if (source.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            return true;

        return compactKeyword.Length > 0 && Compact(source).Contains(compactKeyword, StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsDownloadableUrl(string url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
}
