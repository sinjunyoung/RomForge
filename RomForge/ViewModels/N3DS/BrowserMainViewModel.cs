using Common.Localization;
using Common.Services;
using N3DS.Core.Crypto;
using N3DS.Core.Services;
using RomForge.Core.UI.Guide;

namespace RomForge.ViewModels.N3DS;

public class BrowserMainViewModel : FileBrowserViewModelBase
{
    public override bool HasHelpKey => true;

    public override IReadOnlyList<GuideStep>? BuildGuide() =>
    [
        new GuideStep("Browser.Content", () => Loc.S.Guide3dsBrowserContent, this, () => SourcePath != null),
        new GuideStep("Browser.Nav", () => Loc.S.Guide3dsBrowserNav),
        new GuideStep("Browser.List", () => Loc.S.Guide3dsBrowserList),
        new GuideStep("Browser.Add", () => Loc.S.Guide3dsBrowserAdd),
        new GuideStep("Browser.Clear", () => Loc.S.Guide3dsBrowserClear),
        new GuideStep("Browser.Uncheck", () => Loc.S.Guide3dsBrowserUncheck),
        new GuideStep("Browser.SaveChecked", () => Loc.S.Guide3dsBrowserSaveChecked),
        new GuideStep("Browser.SaveAll", () => Loc.S.Guide3dsBrowserSaveAll)
    ];

    protected override string FormatName => "3DS";

    protected override string OpenFileFilter => "3DS (*.3ds;*.cci;*.zcci;*.cia;*.bcci;*.bcia)|*.3ds;*.cci;*.zcci;*.cia;*.bcci;*.bcia";

    protected override bool IsSupported(string path) => NcsdSourceOpener.IsSupported(path);

    protected override Task<IBrowserSession> OpenSessionAsync(string path) => Task.Run<IBrowserSession>(async () => await N3dsBrowserSession.OpenAsync(path, KeyStoreProvider.Instance.KeyStore));
}
