using PS3.Core.Services;
using System.IO;
using System.Windows;

namespace RomForge.Core;

public static class Ps3PatchDropValidator
{
    public static bool IsValidPatchDrop(IDataObject data)
    {
        if (data.GetData(DataFormats.FileDrop) is not string[] paths || paths.Length != 1)
            return false;

        return IsValidPatchPath(paths[0]);
    }

    public static bool IsValidPatchPath(string path) => PatchDropValidator.IsValidPatchPath(path) || (File.Exists(path) && Ps3IsoPatchSession.IsPackage(path));
}