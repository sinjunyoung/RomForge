using RomForge.Core.ViewModels;

namespace RomForge.ViewModels.N3DS;

public class BundleMainViewModel : MultiToolTabViewModel
{
    public BundlePackViewModel PackVM { get; } = new();

    public BundleUnpackViewModel UnpackVM { get; } = new();

    public BundleMainViewModel()
    {
        Tools.Add(PackVM);
        Tools.Add(UnpackVM);

        InitializeMultiTools();
    }
}
