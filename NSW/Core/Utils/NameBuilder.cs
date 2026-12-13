using NSW.Core.Enums;
using System.Text.RegularExpressions;

namespace NSW.Core.Utils;

public static partial class NameBuilder
{
    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();

    public static string FileNameBuild(string suffix, string krName, string enName, string titleId, string displayVersion, uint titleVersion, int dlcCount, ContainerFormat format = ContainerFormat.Nsp)
    {
        string namePart = BuildNamePart(krName, enName);
        string cleanVersion = SafeVersion(displayVersion);
        bool hasUpdate = cleanVersion != "1.0.0";
        string tagPart = BuildTagPart(true, hasUpdate, dlcCount);
        string infoPart = $"[{titleId.ToUpper()}] {tagPart} [v{cleanVersion}] [v{titleVersion}]";
        string baseName = ComposeBaseName(namePart, infoPart);
        string finalSuffix = BuildFinalSuffix(suffix, format);
        return $"{baseName}_{finalSuffix}";
    }

    public static string FileNameBuild(string suffix, string krName, string enName, string titleId, string displayVersion, uint titleVersion, int dlcCount, bool hasBase, bool hasUpdate, ContainerFormat format = ContainerFormat.Nsp)
    {
        string namePart = BuildNamePart(krName, enName);
        string cleanVersion = SafeVersion(displayVersion);
        string tagPart = BuildTagPart(hasBase, hasUpdate, dlcCount);
        string infoPart = $"[{titleId.ToUpper()}] {tagPart} [v{cleanVersion}] [v{titleVersion}]";
        string baseName = ComposeBaseName(namePart, infoPart);
        string finalSuffix = BuildFinalSuffix(suffix, format);
        return $"{baseName}_{finalSuffix}";
    }

    public static string DisplayNameBuild(string enName, string titleId, string displayVersion, int dlcCount, ContainerFormat format = ContainerFormat.Nsp)
    {
        string namePart = BuildNamePart(string.Empty, enName);
        string cleanVersion = SafeVersion(displayVersion);
        bool hasUpdate = cleanVersion != "1.0.0";
        string tagPart = BuildTagPart(true, hasUpdate, dlcCount);
        string infoPart = $"[{titleId.ToUpper()}] {tagPart} [v{cleanVersion}]";
        string baseName = ComposeBaseName(namePart, infoPart);
        return $"{baseName}.{GetExtension(format)}";
    }

    public static string DisplayNameBuild(string enName, string titleId, string displayVersion, int dlcCount, bool hasBase, bool hasUpdate, ContainerFormat format = ContainerFormat.Nsp)
    {
        string namePart = BuildNamePart(string.Empty, enName);
        string cleanVersion = SafeVersion(displayVersion);
        string tagPart = BuildTagPart(hasBase, hasUpdate, dlcCount);
        string infoPart = $"[{titleId.ToUpper()}] {tagPart} [v{cleanVersion}]";
        string baseName = ComposeBaseName(namePart, infoPart);
        return $"{baseName}.{GetExtension(format)}";
    }

    public static string DisplayNameBuild(string enName, string titleId, string displayVersion)
    {
        string namePart = BuildNamePart(string.Empty, enName);
        string cleanVersion = SafeVersion(displayVersion);
        string infoPart = $"[{titleId.ToUpper()}] [v{cleanVersion}]";
        string baseName = ComposeBaseName(namePart, infoPart);
        return $"{baseName}.nsp";
    }

    public static string SplitFileNameBuild(string krName, string enName, string titleId, string displayVersion, string typeTag, ContainerFormat format = ContainerFormat.Nsp)
    {
        string namePart = BuildNamePart(krName, enName);
        string cleanVersion = typeTag != "DLC" ? $" [v{SafeVersion(displayVersion)}]" : string.Empty;
        string infoPart = $"[{titleId.ToUpper()}] ({typeTag}){cleanVersion}";
        string baseName = ComposeBaseName(namePart, infoPart);
        return $"{baseName}.{GetExtension(format)}";
    }

    public static string CompressDisplayNameBuild(string? krName, string titleId, string displayVersion)
    {
        string namePart = BuildNamePart(krName ?? string.Empty, string.Empty);
        string cleanVersion = SafeVersion(displayVersion);
        string infoPart = $"[{titleId.ToUpper()}] [v{cleanVersion}]";
        return ComposeBaseName(namePart, infoPart);
    }

    public static string BuildNamePart(string krName, string enName)
    {
        krName = Common.Services.Utils.SafeFileName(krName);
        enName = Common.Services.Utils.SafeFileName(enName);

        if (string.IsNullOrWhiteSpace(krName))
            return enName.Trim();

        return string.IsNullOrWhiteSpace(enName) || string.Equals(krName, enName, StringComparison.OrdinalIgnoreCase) ? krName.Trim() : $"{krName} {enName}".Trim();
    }

    public static string BuildTagPart(bool hasBase, bool hasUpdate, int dlcCount)
    {
        var tags = new List<string>();

        if (hasBase)
            tags.Add("B");

        if (hasUpdate)
            tags.Add("U");

        if (dlcCount > 0)
            tags.Add($"{dlcCount}D");

        return tags.Count > 0 ? $"({string.Join("+", tags)})" : string.Empty;
    }

    private static string ComposeBaseName(string namePart, string infoPart) => WhitespaceRegex().Replace($"{namePart} {infoPart}", " ").Trim();

    public  static string BuildFinalSuffix(string suffix, ContainerFormat format)
    {
        string ext = GetExtension(format);
        return HasKnownExtension(suffix) ? suffix : $"{suffix}.{ext}";
    }

    private static bool HasKnownExtension(string suffix) => suffix.EndsWith(".nsp", StringComparison.OrdinalIgnoreCase) || suffix.EndsWith(".nsz", StringComparison.OrdinalIgnoreCase) || suffix.EndsWith(".xci", StringComparison.OrdinalIgnoreCase) || suffix.EndsWith(".xcz", StringComparison.OrdinalIgnoreCase);

    private static string GetExtension(ContainerFormat format) => format switch
    {
        ContainerFormat.Nsp => "nsp",
        ContainerFormat.Nsz => "nsz",
        ContainerFormat.Xci => "xci",
        ContainerFormat.Xcz => "xcz",
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, null)
    };

    private static string SafeVersion(string version)
    {
        string clean = Common.Services.Utils.SafeFileName(NormalizeVersion(version));

        return clean.Length == 0 ? "1.0.0" : clean;
    }

    public static string NormalizeVersion(string version)
    {
        if (string.IsNullOrWhiteSpace(version))
            return "1.0.0";

        version = version.Trim();

        if (version.StartsWith("v", StringComparison.OrdinalIgnoreCase))
            return version[1..].Trim();

        return version;
    }
}