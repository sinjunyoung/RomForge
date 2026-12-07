using Common.Localization;
using RomForge.Core.UI.Guide;
using RomForge.Core;
using RomForge.Core.UI.Command;
using RomForge.Core.ViewModels;
using System.IO;
using System.Windows;
using System.Windows.Input;

namespace RomForge.ViewModels.Settings;

public class PatchSettingsMainViewModel : ToolTabViewModel
{
    public ICommand BrowseOutputCommand { get; }

    public bool AutoCompress { get => AppConfig.Instance.Patch.AutoCompress; set { AppConfig.Instance.Patch.AutoCompress = value; OnPropertyChanged(); } }

    public bool UseCustomOutputPath
    {
        get => AppConfig.Instance.Patch.UseNormalPatchCustomOutputPath;
        set
        {
            if (value && string.IsNullOrWhiteSpace(AppConfig.Instance.Patch.OutputPath))
                AppConfig.Instance.Patch.OutputPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "output");

            AppConfig.Instance.Patch.UseNormalPatchCustomOutputPath = value;
            OnPropertyChanged();
        }
    }

    public string? OutputPath { get => AppConfig.Instance.Patch.OutputPath; set { AppConfig.Instance.Patch.OutputPath = value; OnPropertyChanged(); } }

    public Visibility OutputPathVisibility => UseCustomOutputPath ? Visibility.Visible : Visibility.Collapsed;

    public Visibility OutputHintVisibility => string.IsNullOrWhiteSpace(OutputPath) ? Visibility.Visible : Visibility.Collapsed;

    public override IReadOnlyList<GuideStep>? BuildGuide()
    {
        List<GuideStep> steps =
        [
            new GuideStep("Settings.Patch.AutoCompress", () => Loc.S.GuideSettingsPatchAutoCompress),
            new GuideStep("Settings.Patch.OutputFolder", () => Loc.S.GuideSettingsPatchOutputFolder)
        ];

        if (UseCustomOutputPath)
            steps.Add(new GuideStep("Settings.Patch.OutputPath", () => Loc.S.GuideSettingsPatchOutputPath));

        return steps;
    }

    public PatchSettingsMainViewModel()
    {
        BrowseOutputCommand = new RelayCommand(_ => BrowseOutput());

        AppConfig.Instance.Patch.PropertyChanged += (s, e) =>
        {
            if (e.PropertyName == nameof(PatchConfig.AutoCompress))
                OnPropertyChanged(nameof(AutoCompress));
            else if (e.PropertyName == nameof(PatchConfig.UseNormalPatchCustomOutputPath))
            {
                OnPropertyChanged(nameof(UseCustomOutputPath));
                OnPropertyChanged(nameof(OutputPathVisibility));
            }
            else if (e.PropertyName == nameof(PatchConfig.OutputPath))
            {
                OnPropertyChanged(nameof(OutputPath));
                OnPropertyChanged(nameof(OutputHintVisibility));
            }
        };
    }

    private void BrowseOutput()
    {
        var dlg = new Ookii.Dialogs.Wpf.VistaFolderBrowserDialog
        {
            Description = Loc.S.ToolTipBrowseOutput,
            UseDescriptionForTitle = true
        };

        if (dlg.ShowDialog() == true)
            OutputPath = dlg.SelectedPath;
    }
}