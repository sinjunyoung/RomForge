using Common.Services;
using RomForge.Core.Services.WiiU;
using WiiU.Core.Services;

namespace RomForge.ViewModels.WiiU;

public class BrowserMainViewModel : FileBrowserViewModelBase
{
    protected override string FormatName => "Wii U";

    protected override string OpenFileFilter => "Wii U (*.wua;*.wud;*.wux)|*.wua;*.wud;*.wux";

    protected override bool AllowMultiple => true;

    protected override bool IsSupported(string path) => Converter.IsSupportedInput(path);

    protected override Task<IBrowserSession> OpenSessionAsync(string path) => OpenAsync([path]);

    protected override Task<IBrowserSession> OpenSessionAsync(IReadOnlyList<string> paths) => OpenAsync(paths);

    private static Task<IBrowserSession> OpenAsync(IReadOnlyList<string> paths) => Task.Run<IBrowserSession>(() => WiiUBrowserSession.Open(paths, WiiUKeyLocator.KeysPath));
}
