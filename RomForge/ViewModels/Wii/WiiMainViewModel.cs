using RomForge.Core.ViewModels;

namespace RomForge.ViewModels.Wii;

public class WiiMainViewModel : MultiToolTabViewModel
{
    public RepackMainViewModel RepackVM { get; } = new();

    public BrowserMainViewModel BrowserVM { get; } = new();

    public WiiMainViewModel()
    {
        Tools.Add(RepackVM);
        Tools.Add(BrowserVM);

        InitializeMultiTools();
    }
}
