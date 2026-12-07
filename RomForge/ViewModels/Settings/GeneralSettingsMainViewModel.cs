using Microsoft.Win32;
using RomForge.Core.UI.Guide;
using RomForge.Core;
using RomForge.Core.Services;
using RomForge.Core.UI.Command;
using RomForge.Core.ViewModels;
using System.Windows;
using System.Windows.Input;
using Common.Localization;

namespace RomForge.ViewModels.Settings;

public class GeneralSettingsMainViewModel : ToolTabViewModel
{
    public static IReadOnlyList<LocalizedStrings> AvailableLanguages => Loc.Available;

    public LocalizedStrings SelectedLanguage
    {
        get => Loc.Instance.Current;
        set
        {
            if (value != null && !ReferenceEquals(Loc.Instance.Current, value))
            {
                Loc.Instance.Set(value.Code);
                AppConfig.Instance.Common.Language = value.Code;
                OnPropertyChanged();
            }
        }
    }

    public bool Topmost
    {
        get => AppConfig.Instance.Common.Topmost;
        set
        {
            AppConfig.Instance.Common.Topmost = value;
            OnPropertyChanged();
        }
    }

    public bool AutoCheckUpdate { get => AppConfig.Instance.Common.AutoCheckUpdate; set { AppConfig.Instance.Common.AutoCheckUpdate = value; OnPropertyChanged(); } }

    public bool IsMuted
    {
        get => AppConfig.Instance.Common.IsMuted;
        set
        {
            AppConfig.Instance.Common.IsMuted = value;

            if (!value)
                _ = SoundPlayer.PlayCompleteAsync();

            OnPropertyChanged();
        }
    }

    public double SoundVolume
    {
        get => AppConfig.Instance.Common.SoundVolume;
        set
        {
            AppConfig.Instance.Common.SoundVolume = value;

            _ = SoundPlayer.PlayCompleteAsync();
            OnPropertyChanged();
        }
    }

    public string CompleteSoundPath
    {
        get => AppConfig.Instance.Common.CompleteSoundPath;
        set
        {
            AppConfig.Instance.Common.CompleteSoundPath = value;

            _ = SoundPlayer.PlayAsync(value, "complete.mp3");
            OnPropertyChanged();
            OnPropertyChanged(nameof(CompleteSoundHintVisibility));
        }
    }

    public string CancelSoundPath
    {
        get => AppConfig.Instance.Common.CancelSoundPath;
        set
        {
            AppConfig.Instance.Common.CancelSoundPath = value;

            _ = SoundPlayer.PlayAsync(value, "cancel.mp3");
            OnPropertyChanged();
            OnPropertyChanged(nameof(CancelSoundHintVisibility));
        }
    }

    public string ErrorSoundPath
    {
        get => AppConfig.Instance.Common.ErrorSoundPath;
        set
        {
            AppConfig.Instance.Common.ErrorSoundPath = value;

            _ = SoundPlayer.PlayAsync(value, "error.mp3");
            OnPropertyChanged();
            OnPropertyChanged(nameof(ErrorSoundHintVisibility));
        }
    }

    public Visibility CompleteSoundHintVisibility => string.IsNullOrEmpty(CompleteSoundPath) ? Visibility.Visible : Visibility.Collapsed;

    public Visibility CancelSoundHintVisibility => string.IsNullOrEmpty(CancelSoundPath) ? Visibility.Visible : Visibility.Collapsed;

    public Visibility ErrorSoundHintVisibility => string.IsNullOrEmpty(ErrorSoundPath) ? Visibility.Visible : Visibility.Collapsed;

    public ICommand BrowseCompleteSoundCommand { get; }

    public ICommand BrowseCancelSoundCommand { get; }

    public ICommand BrowseErrorSoundCommand { get; }

    public override IReadOnlyList<GuideStep>? BuildGuide()
    {
        List<GuideStep> steps =
        [
            new GuideStep("Settings.General.Language", () => Loc.S.GuideSettingsGeneralLanguage),
            new GuideStep("Settings.General.Topmost", () => Loc.S.GuideSettingsGeneralTopmost),
            new GuideStep("Settings.General.Update", () => Loc.S.GuideSettingsGeneralUpdate),
            new GuideStep("Settings.General.Sound", () => Loc.S.GuideSettingsGeneralSoundToggle),
            new GuideStep("Settings.General.Volume", () => Loc.S.GuideSettingsGeneralVolume)
        ];

        if (!IsMuted)
        {
            steps.Add(new GuideStep("Settings.General.SoundComplete", () => Loc.S.GuideSettingsGeneralSoundComplete));
            steps.Add(new GuideStep("Settings.General.SoundCancel", () => Loc.S.GuideSettingsGeneralSoundCancel));
            steps.Add(new GuideStep("Settings.General.SoundError", () => Loc.S.GuideSettingsGeneralSoundError));
        }

        return steps;
    }

    public GeneralSettingsMainViewModel()
    {
        if (!string.IsNullOrEmpty(AppConfig.Instance.Common.Language))
            Loc.Instance.Set(AppConfig.Instance.Common.Language);

        Loc.Instance.PropertyChanged += (s, e) =>
        {
            if (e.PropertyName == nameof(Loc.Instance.Current))
                OnPropertyChanged(nameof(SelectedLanguage));
        };

        AppConfig.Instance.Common.PropertyChanged += (s, e) =>
        {
            if (e.PropertyName == nameof(CommonConfig.Language))
                OnPropertyChanged(nameof(SelectedLanguage));
            else if (e.PropertyName == nameof(CommonConfig.Topmost))
                OnPropertyChanged(nameof(Topmost));
            else if (e.PropertyName == nameof(CommonConfig.AutoCheckUpdate))
                OnPropertyChanged(nameof(AutoCheckUpdate));
            else if (e.PropertyName == nameof(CommonConfig.IsMuted))
                OnPropertyChanged(nameof(IsMuted));
            else if (e.PropertyName == nameof(CommonConfig.SoundVolume))
                OnPropertyChanged(nameof(SoundVolume));
            else if (e.PropertyName == nameof(CommonConfig.CompleteSoundPath))
            {
                OnPropertyChanged(nameof(CompleteSoundPath));
                OnPropertyChanged(nameof(CompleteSoundHintVisibility));
            }
            else if (e.PropertyName == nameof(CommonConfig.CancelSoundPath))
            {
                OnPropertyChanged(nameof(CancelSoundPath));
                OnPropertyChanged(nameof(CancelSoundHintVisibility));
            }
            else if (e.PropertyName == nameof(CommonConfig.ErrorSoundPath))
            {
                OnPropertyChanged(nameof(ErrorSoundPath));
                OnPropertyChanged(nameof(ErrorSoundHintVisibility));
            }
        };

        BrowseCompleteSoundCommand = new RelayCommand(_ => BrowseSoundFile(path => CompleteSoundPath = path));
        BrowseCancelSoundCommand = new RelayCommand(_ => BrowseSoundFile(path => CancelSoundPath = path));
        BrowseErrorSoundCommand = new RelayCommand(_ => BrowseSoundFile(path => ErrorSoundPath = path));
    }

    private static void BrowseSoundFile(Action<string> setPathAction)
    {
        var openFileDialog = new OpenFileDialog
        {
            Filter = "Audio Files (*.mp3;*.wav)|*.mp3;*.wav|All Files (*.*)|*.*"
        };

        if (openFileDialog.ShowDialog() == true)
            setPathAction(openFileDialog.FileName);
    }
}