using RomForge.Core;
using RomForge.Core.UI.Guide;
using Common.Localization;
using RomForge.Core.ViewModels;

namespace RomForge.ViewModels.Settings;

public class PSSettingsMainViewModel() : ToolTabViewModel
{
    public override IReadOnlyList<GuideStep>? BuildGuide() =>
    [
        new GuideStep("Settings.Ps.Level", () => Loc.S.GuideSettingsPsLevel),
        new GuideStep("Settings.Ps.Output", () => Loc.S.GuideSettingsPsOutput),
        new GuideStep("Settings.Ps.Case", () => Loc.S.GuideSettingsPsCase)
    ];

    public double CompressLevel
    {
        get => AppConfig.Instance.PS1.CompressLevel;
        set { AppConfig.Instance.PS1.CompressLevel = (int)value; OnPropertyChanged(); }
    }

    public bool UseGameIdMode
    {
        get => AppConfig.Instance.PS1.UseGameIdMode;
        set
        {
            AppConfig.Instance.PS1.UseGameIdMode = value;

            if (value)
                AppConfig.Instance.PS1.UseFileNameMode = false;

            OnPropertyChanged();
            OnPropertyChanged(nameof(UseFileNameMode));
        }
    }

    public bool UseFileNameMode
    {
        get => AppConfig.Instance.PS1.UseFileNameMode;
        set
        {
            AppConfig.Instance.PS1.UseFileNameMode = value;

            if (value)
                AppConfig.Instance.PS1.UseGameIdMode = false;

            OnPropertyChanged();
            OnPropertyChanged(nameof(UseGameIdMode));
        }
    }

    public bool UseUpperCase
    {
        get => AppConfig.Instance.PS1.UseUpperCase;
        set
        {
            AppConfig.Instance.PS1.UseUpperCase = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ExtensionText));
        }
    }

    public string ExtensionText => UseUpperCase ? "PBP" : "pbp";
}