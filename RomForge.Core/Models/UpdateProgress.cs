namespace RomForge.Core.Models;

public enum UpdateStage
{
    Downloading,
    Preparing
}

public readonly record struct UpdateProgress(UpdateStage Stage, double Percent);
