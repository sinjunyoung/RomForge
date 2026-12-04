using Common.Localization;
using Common.Services;
using RomForge.Core.UI.Guide;
using WiiGC.Core.Services.Wii;

namespace RomForge.ViewModels.Wii;

public class BrowserMainViewModel : FileBrowserViewModelBase
{
    public override bool HasHelpKey => true;

    public override IReadOnlyList<GuideStep>? BuildGuide() =>
    [
        new GuideStep("Browser.Content", () => Loc.S.GuideWiiBrowserContent, this, () => SourcePath != null),
        new GuideStep("Browser.Nav", () => Loc.S.GuideWiiBrowserNav),
        new GuideStep("Browser.List", () => Loc.S.GuideWiiBrowserList),
        new GuideStep("Browser.Add", () => Loc.S.GuideWiiBrowserAdd),
        new GuideStep("Browser.Clear", () => Loc.S.GuideWiiBrowserClear),
        new GuideStep("Browser.Uncheck", () => Loc.S.GuideWiiBrowserUncheck),
        new GuideStep("Browser.SaveChecked", () => Loc.S.GuideWiiBrowserSaveChecked),
        new GuideStep("Browser.SaveAll", () => Loc.S.GuideWiiBrowserSaveAll)
    ];

    protected override string FormatName => "Wii";

    protected override string OpenFileFilter => "Wii (*.iso;*.wbfs;*.rvz;*.wia)|*.iso;*.wbfs;*.rvz;*.wia";

    protected override bool IsSupported(string path) => RepackMainViewModel.IsSupportedDisc(path);

    protected override Task<IBrowserSession> OpenSessionAsync(string path) => Task.Run<IBrowserSession>(() => WiiBrowserSession.Open(path));
}
