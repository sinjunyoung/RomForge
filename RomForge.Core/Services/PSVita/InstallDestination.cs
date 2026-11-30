using Common.Localization;
using Common.Models;
using Vita.Core.Models;
using RomForge.Core.Models.PSVita;

namespace RomForge.Core.Services.PSVita;

public static class InstallDestination
{
    public static string Resolve(OutputTarget target, string targetPath, EmulatorTarget? emulator, Action<string, LogLevel> log)
    {
        if (target != OutputTarget.Emu)
            return targetPath;

        var emu = emulator ?? throw new InvalidOperationException(Loc.S.ErrPsvPatchEmuPathRequired);

        log(Loc.S.LogPsvPatchEmuUx0Path(emu.Ux0Path), LogLevel.Info);

        return emu.Ux0Path;
    }
}