using Common.Localization;
using Common.Services;
using RomForge.Core.UI.Guide;
using RomForge.Core.Services.WiiU;
using WiiU.Core.Services;

namespace RomForge.ViewModels.WiiU;

public class BrowserMainViewModel : FileBrowserViewModelBase
{
    public override bool HasHelpKey => true;

    public override IReadOnlyList<GuideStep>? BuildGuide() =>
    [
        new GuideStep("Browser.Content", () => Loc.S.GuideWiiUBrowserContent, this, () => SourcePath != null),
        new GuideStep("Browser.Nav", () => Loc.S.GuideWiiUBrowserNav),
        new GuideStep("Browser.List", () => Loc.S.GuideWiiUBrowserList),
        new GuideStep("Browser.Add", () => Loc.S.GuideWiiUBrowserAdd),
        new GuideStep("Browser.Clear", () => Loc.S.GuideWiiUBrowserClear),
        new GuideStep("Browser.Uncheck", () => Loc.S.GuideWiiUBrowserUncheck),
        new GuideStep("Browser.SaveChecked", () => Loc.S.GuideWiiUBrowserSaveChecked),
        new GuideStep("Browser.SaveAll", () => Loc.S.GuideWiiUBrowserSaveAll)
    ];

    protected override string FormatName => "Wii U";

    protected override string OpenFileFilter => "Wii U (*.wua;*.wud;*.wux)|*.wua;*.wud;*.wux";

    protected override bool AllowMultiple => true;

    protected override bool IsSupported(string path) => Converter.IsSupportedInput(path);

    protected override Task<IBrowserSession> OpenSessionAsync(string path) => OpenAsync([path]);

    protected override Task<IBrowserSession> OpenSessionAsync(IReadOnlyList<string> paths) => OpenAsync(paths);

    private static Task<IBrowserSession> OpenAsync(IReadOnlyList<string> paths) => Task.Run<IBrowserSession>(() => WiiUBrowserSession.Open(paths, WiiUKeyLocator.KeysPath));
}
