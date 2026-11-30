namespace RomForge.Core.Models.PSVita;

public sealed record EmulatorTarget(string Ux0Path, string? TexturesPath, string? RootPath, string? ExePath)
{
    public bool CanLaunch => RootPath != null && ExePath != null;
}