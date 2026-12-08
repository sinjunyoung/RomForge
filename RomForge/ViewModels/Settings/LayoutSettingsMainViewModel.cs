using Common.Localization;
using RomForge.Core.Models;
using RomForge.Core.UI.Guide;
using RomForge.Core.ViewModels;

namespace RomForge.ViewModels.Settings;

public class LayoutSettingsMainViewModel : ToolTabViewModel
{
    public IReadOnlyList<LayoutTabItemViewModel> Items { get; }

    public bool IsRestartRequired => Items.Any(i => i.IsChanged);

    public override IReadOnlyList<GuideStep>? BuildGuide()
    {
        List<GuideStep> steps =
        [
            new GuideStep("Settings.Layout.Tabs", () => Loc.S.GuideSettingsLayoutTabs),
            new GuideStep("Settings.Layout.Restart", () => Loc.S.GuideSettingsLayoutRestart)
        ];

        return steps;
    }

    public LayoutSettingsMainViewModel()
    {
        Items = [.. MainTabInfo.All
            .Where(i => i.Key != MainTabKey.Settings)
            .Select(i => new LayoutTabItemViewModel(i, () => OnPropertyChanged(nameof(IsRestartRequired))))];

        Loc.Instance.PropertyChanged += (s, e) =>
        {
            if (e.PropertyName == nameof(Loc.Instance.Current))
            {
                foreach (var item in Items)
                    item.RefreshTitle();
            }
        };
    }
}
