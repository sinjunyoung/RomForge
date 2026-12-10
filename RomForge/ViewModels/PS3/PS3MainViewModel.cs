using RomForge.Core.Services.PS3;
using RomForge.Core.ViewModels;

namespace RomForge.ViewModels.PS3;

public class PS3MainViewModel : MultiToolTabViewModel
{
    public RepackMainViewModel RepackVM { get; } = new();

    public BrowserMainViewModel BrowserVM { get; } = new();

    public DownloadMainViewModel DownloadVM { get; } = new();

    public bool HasCatalog { get; } = Ps3CatalogService.RequiredFilesExist;

    public PS3MainViewModel()
    {
        Tools.Add(RepackVM);
        Tools.Add(DownloadVM);
        Tools.Add(BrowserVM);

        InitializeMultiTools();
    }
}