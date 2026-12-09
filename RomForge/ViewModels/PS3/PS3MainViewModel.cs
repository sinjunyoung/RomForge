using RomForge.Core.ViewModels;

namespace RomForge.ViewModels.PS3;

public class PS3MainViewModel : MultiToolTabViewModel
{
    public BrowserMainViewModel BrowserVM { get; } = new();

    public PS3MainViewModel()
    {
        Tools.Add(BrowserVM);

        InitializeMultiTools();
    }
}