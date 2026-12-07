using Common.Localization;
using RomForge.Core.UI.Guide;
using Common.Models;
using RomForge.Core;
using RomForge.Core.ViewModels;

namespace RomForge.ViewModels.Settings;

public class CompressSettingsMainViewModel : ToolTabViewModel
{
    public int SelectedTabIndex { get; set { SetProperty(ref field, value); } }

    public IReadOnlyList<ChdmanCompressionOption> ChdmanCompressionOptions { get; } =
        [
        new("zlib", () => Loc.S.OptionChdmanZlib),
        new("zstd", () => Loc.S.OptionChdmanZstd),
        new("lzma", () => Loc.S.OptionChdmanLzma),
    ];

    public ChdmanCompressionOption ChdmanCompression
    {
        get => ChdmanCompressionOptions.First(x => x.Value == AppConfig.Instance.Chdman.Compression);
        set { AppConfig.Instance.Chdman.Compression = value.Value; OnPropertyChanged(); }
    }

    public double SwitchCompressLevel
    {
        get => AppConfig.Instance.Switch.CompressLevel;
        set { AppConfig.Instance.Switch.CompressLevel = (int)value; OnPropertyChanged(); }
    }

    public SwitchCompressionMode SwitchCompressionMode
    {
        get => AppConfig.Instance.Switch.CompressionMode;
        set
        {
            if (AppConfig.Instance.Switch.CompressionMode == value)
                return;

            AppConfig.Instance.Switch.CompressionMode = value;

            OnPropertyChanged();
        }
    }

    public AzaharCompressionMode AzaharCompressionMode
    {
        get => AppConfig.Instance.Azahar.CompressionMode;
        set
        {
            if (AppConfig.Instance.Azahar.CompressionMode == value)
                return;

            AppConfig.Instance.Azahar.CompressionMode = value;
            OnPropertyChanged();
        }
    }

    public double WiiGCCompressLevel
    {
        get => AppConfig.Instance.WiiGC.CompressLevel;
        set { AppConfig.Instance.WiiGC.CompressLevel = (int)value; OnPropertyChanged(); }
    }

    public override IReadOnlyList<GuideStep>? BuildGuide() =>
    [
        new GuideStep("Settings.Compress.Chdman", () => Loc.S.GuideSettingsCompressChdman, null, null, () => SelectedTabIndex = 0),
        new GuideStep("Settings.Compress.SwitchMode", () => Loc.S.GuideSettingsCompressSwitchMode, null, null, () => SelectedTabIndex = 1),
        new GuideStep("Settings.Compress.SwitchLevel", () => Loc.S.GuideSettingsCompressSwitchLevel, null, null, () => SelectedTabIndex = 1),
        new GuideStep("Settings.Compress.Azahar", () => Loc.S.GuideSettingsCompressAzahar, null, null, () => SelectedTabIndex = 2),
        new GuideStep("Settings.Compress.WiiGC", () => Loc.S.GuideSettingsCompressWiiGC, null, null, () => SelectedTabIndex = 3)
    ];

    public CompressSettingsMainViewModel()
    {
        AppConfig.Instance.Switch.PropertyChanged += (s, e) =>
        {
            if (e.PropertyName == nameof(SwitchConfig.CompressionMode))
                OnPropertyChanged(nameof(SwitchCompressionMode));
        };
    }
}