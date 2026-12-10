using Common.Services;
using PS3.Core.Services;
using RomForge.Core.Models.PS3;
using System.Globalization;
using System.IO;

namespace RomForge.Core.Services.PS3;

public static class Ps3TitleInfoReader
{
    private const string ParamSfoName = "PARAM.SFO";
    private const string IconName = "ICON0.PNG";
    private const string UpdateCategory = "GD";
    private const decimal FirstVersion = 1.00m;
    private const long MaxSfoBytes = 1024 * 1024;
    private const long MaxIconBytes = 4 * 1024 * 1024;

    public static Ps3TitleInfo Read(IBrowserSession session)
    {
        byte[]? sfo = ReadFile(session, ParamSfoName, MaxSfoBytes);
        byte[]? icon = ReadFile(session, IconName, MaxIconBytes);

        if (sfo is null)
            return new Ps3TitleInfo(null, null, null, null, false, icon);

        return new Ps3TitleInfo(Ps3Sfo.ReadString(sfo, "TITLE_ID"), Ps3Sfo.ReadString(sfo, "TITLE"), Ps3Sfo.ReadString(sfo, "APP_VER") ?? Ps3Sfo.ReadString(sfo, "VERSION"), Ps3Sfo.ReadString(sfo, "CATEGORY"), true, icon);
    }

    public static Ps3TitleRole DetectRole(bool isIso, bool isPatchPackage, Ps3TitleInfo info)
    {
        if (isIso)
            return Ps3TitleRole.Base;

        if (isPatchPackage && IsAfterFirstVersion(info.Version))
            return Ps3TitleRole.Update;

        if (!info.HasParamSfo)
            return Ps3TitleRole.Dlc;

        return string.Equals(info.Category, UpdateCategory, StringComparison.OrdinalIgnoreCase) ? Ps3TitleRole.Update : Ps3TitleRole.Base;
    }

    private static bool IsAfterFirstVersion(string? version) => !decimal.TryParse(version, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal value) || value > FirstVersion;

    private static byte[]? ReadFile(IBrowserSession session, string name, long maxBytes)
    {
        var file = session.Files
            .Where(f => string.Equals(Path.GetFileName(f.Path), name, StringComparison.OrdinalIgnoreCase) && f.Size <= maxBytes)
            .OrderBy(f => f.Path.Count(c => c == '/'))
            .FirstOrDefault();

        if (file is null)
            return null;

        try
        {
            using var memory = new MemoryStream();

            session.Save(file, memory, false, null);

            return memory.ToArray();
        }
        catch
        {
            return null;
        }
    }
}