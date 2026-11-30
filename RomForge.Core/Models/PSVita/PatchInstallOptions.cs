using Vita.Core.Models;

namespace RomForge.Core.Models.PSVita;

public sealed record PatchInstallOptions(OutputTarget Target, PatchOutputMode Mode, string TargetPath, bool IncludeDlc, EmulatorTarget? Emulator = null);