using Common.Localization;
using Common.Services;
using PSP.Core.Services;
using RomForge.Core.UI.Guide;
using System.IO;

namespace RomForge.ViewModels.PSP;

public class BrowserMainViewModel : FileBrowserViewModelBase
{
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase) { ".iso", ".cso", ".zso", ".chd" };

    public override IReadOnlyList<GuideStep>? BuildGuide() =>
    [
        new GuideStep("Browser.Content", () => Loc.S.GuidePspBrowserContent, this, () => SourcePath != null),
        new GuideStep("Browser.Nav", () => Loc.S.GuidePspBrowserNav),
        new GuideStep("Browser.List", () => Loc.S.GuidePspBrowserList),
        new GuideStep("Browser.Add", () => Loc.S.GuidePspBrowserAdd),
        new GuideStep("Browser.Clear", () => Loc.S.GuidePspBrowserClear),
        new GuideStep("Browser.Uncheck", () => Loc.S.GuidePspBrowserUncheck),
        new GuideStep("Browser.SaveChecked", () => Loc.S.GuidePspBrowserSaveChecked),
        new GuideStep("Browser.SaveAll", () => Loc.S.GuidePspBrowserSaveAll)
    ];

    protected override string FormatName => "PSP ISO/CSO/ZSO/CHD";

    protected override string OpenFileFilter => "PSP ISO/CSO/ZSO/CHD (*.iso;*.cso;*.zso;*.chd)|*.iso;*.cso;*.zso;*.chd";

    protected override bool IsSupported(string path) => Extensions.Contains(Path.GetExtension(path));

    protected override Task<IBrowserSession> OpenSessionAsync(string path) => Task.Run<IBrowserSession>(() => IsoBrowserSession.Open(PspDiscStream.Open(path, FormatName), path, FormatName));
}