using Common.Localization;
using System.IO;
using RomForge.Core.Models.PSVita;

namespace RomForge.Core.Services.PSVita;

public static class EmulatorTargetResolver
{
    private const string Ux0FolderName = "ux0";
    private const string TexturesFolderName = "textures";
    private const string ExeFileName = "Vita3K.exe";

    public static EmulatorTarget Resolve(string? root, string? ux0, string? textures)
    {
        bool hasRoot = !string.IsNullOrWhiteSpace(root);
        bool hasUx0 = !string.IsNullOrWhiteSpace(ux0);

        if (hasRoot && !hasUx0 && IsBareUx0Folder(root!))
        {
            ux0 = root;
            root = null;
            hasRoot = false;
            hasUx0 = true;
        }

        if (!hasRoot && !hasUx0)
            throw new InvalidOperationException(Loc.S.ErrPsvPatchEmuPathRequired);

        var info = hasRoot ? LocateVita3k(root!, hasUx0) : null;

        string ux0Path = hasUx0 ? Path.GetFullPath(ux0!) : Path.Combine(info!.PrefPath, Ux0FolderName);

        if (hasUx0 && !Directory.Exists(ux0Path))
            throw new DirectoryNotFoundException(Loc.S.ErrPsvPatchInstallPathNotFound(ux0Path));

        string? texturesPath = !string.IsNullOrWhiteSpace(textures)
            ? Path.GetFullPath(textures)
            : info is null ? null : Path.Combine(info.RootPath, TexturesFolderName);

        return new EmulatorTarget(ux0Path, texturesPath, info?.RootPath, info?.ExePath);
    }

    private static bool IsBareUx0Folder(string path)
    {
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

        return string.Equals(Path.GetFileName(full), Ux0FolderName, StringComparison.OrdinalIgnoreCase)
            && !File.Exists(Path.Combine(full, ExeFileName));
    }

    private static Vita3kInfo? LocateVita3k(string root, bool ux0Specified)
    {
        string full = Path.GetFullPath(root);

        if (!Directory.Exists(full))
            return ux0Specified ? null : throw new DirectoryNotFoundException(Loc.S.ErrPsvPatchInstallPathNotFound(full));

        if (!File.Exists(Path.Combine(full, ExeFileName)))
            return ux0Specified ? null : throw new FileNotFoundException(Loc.S.ErrPsvPatchVita3kExeNotFound(full));

        return Vita3kLocator.Resolve(full);
    }
}