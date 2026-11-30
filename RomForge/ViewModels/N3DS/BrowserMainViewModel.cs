using Common.Services;
using N3DS.Core.Crypto;
using N3DS.Core.Services;

namespace RomForge.ViewModels.N3DS;

public class BrowserMainViewModel : FileBrowserViewModelBase
{
    protected override string FormatName => "3DS";

    protected override string OpenFileFilter => "3DS (*.3ds;*.cci;*.zcci;*.cia)|*.3ds;*.cci;*.zcci;*.cia";

    protected override bool IsSupported(string path) => NcsdSourceOpener.IsSupported(path);

    protected override Task<IBrowserSession> OpenSessionAsync(string path) => Task.Run<IBrowserSession>(async () => await N3dsBrowserSession.OpenAsync(path, KeyStoreProvider.Instance.KeyStore));
}
