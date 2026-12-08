using RomForge.Core.ViewModels;

namespace RomForge.ViewModels.Settings;

public class SettingsMainViewModel : MultiToolTabViewModel
{
    public GeneralSettingsMainViewModel General { get; } = new();

    public LayoutSettingsMainViewModel Layout { get; } = new();

    public PatchSettingsMainViewModel Patch { get; } = new();

    public CompressSettingsMainViewModel Compress { get; } = new();

    public PSSettingsMainViewModel PS1 { get; } = new();

    public KeyFileSettingsMainViewModel KeyFiles { get; } = new();

    public VitaSettingsMainViewModel Vita { get; } = new();

    public SettingsMainViewModel()
    {
        Tools.Add(General);
        Tools.Add(Layout);
        Tools.Add(Patch);
        Tools.Add(Compress);
        Tools.Add(KeyFiles);
        Tools.Add(PS1);
        Tools.Add(Vita);

        InitializeMultiTools();
    }
}