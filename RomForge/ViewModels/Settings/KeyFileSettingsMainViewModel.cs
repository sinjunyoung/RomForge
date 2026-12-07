using RomForge.Core;
using RomForge.Core.UI.Guide;
using Common.Localization;
using RomForge.Core.ViewModels;
using RomForge.Core.ViewModels.Settings;

namespace RomForge.ViewModels.Settings;

public class KeyFileSettingsMainViewModel : ToolTabViewModel
{
    public IReadOnlyList<KeyFilePathItemViewModel> SwitchItems { get; }

    public IReadOnlyList<KeyFilePathItemViewModel> WiiUItems { get; }

    public IReadOnlyList<KeyFilePathItemViewModel> N3dsItems { get; }

    public int SelectedTabIndex { get; set { SetProperty(ref field, value); } }

    public override IReadOnlyList<GuideStep>? BuildGuide() =>
    [
        new GuideStep("Settings.Keys.Switch", () => Loc.S.GuideSettingsKeysSwitch, null, null, () => SelectedTabIndex = 0),
        new GuideStep("Settings.Keys.WiiU", () => Loc.S.GuideSettingsKeysWiiU, null, null, () => SelectedTabIndex = 1),
        new GuideStep("Settings.Keys.N3ds", () => Loc.S.GuideSettingsKeysN3ds, null, null, () => SelectedTabIndex = 2)
    ];

    public KeyFileSettingsMainViewModel()
    {
        var config = AppConfig.Instance.KeyFiles;

        SwitchItems = [KeyFileItems.SwitchProdKeys(config)];
        WiiUItems = [KeyFileItems.WiiUKeys(config)];
        N3dsItems = [KeyFileItems.N3dsAesKeys(config), KeyFileItems.N3dsBoot9(config), KeyFileItems.N3dsSeedDb(config)];
    }
}