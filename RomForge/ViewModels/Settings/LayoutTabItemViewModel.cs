using RomForge.Core;
using RomForge.Core.ViewModels;
using System.Windows.Media;

namespace RomForge.ViewModels.Settings;

public class LayoutTabItemViewModel : ViewModelBase
{
    private readonly MainTabInfo _info;
    private readonly bool _initialValue;
    private readonly Action _changed;

    public LayoutTabItemViewModel(MainTabInfo info, Action changed)
    {
        _info = info;
        _changed = changed;
        _initialValue = AppConfig.Instance.Layout.IsVisible(info.Key);
    }

    public string Title => _info.Title;

    public ImageSource Icon => _info.Icon;

    public bool IsChanged => IsVisible != _initialValue;

    public bool IsVisible
    {
        get => AppConfig.Instance.Layout.IsVisible(_info.Key);
        set
        {
            AppConfig.Instance.Layout.SetVisible(_info.Key, value);
            OnPropertyChanged();
            _changed();
        }
    }

    public void RefreshTitle() => OnPropertyChanged(nameof(Title));
}
