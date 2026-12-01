using Common.Services;
using WiiGC.Core.Services.Wii;

namespace RomForge.ViewModels.Wii;

public class BrowserMainViewModel : FileBrowserViewModelBase
{
    protected override string FormatName => "Wii";

    protected override string OpenFileFilter => "Wii (*.iso;*.wbfs;*.rvz;*.wia)|*.iso;*.wbfs;*.rvz;*.wia";

    protected override bool IsSupported(string path) => RepackMainViewModel.IsSupportedDisc(path);

    protected override Task<IBrowserSession> OpenSessionAsync(string path) => Task.Run<IBrowserSession>(() => WiiBrowserSession.Open(path));
}
