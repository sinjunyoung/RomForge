using Common.Localization;
using Common.Models;
using Common.Services;
using PS3.Core.Services;
using RomForge.Core.UI.Guide;
using System.IO;
using System.Windows;

namespace RomForge.ViewModels.PS3;

public class BrowserMainViewModel : FileBrowserViewModelBase
{
    private const string IsoExtension = ".iso";
    private const string PkgExtension = ".pkg";
    private const string IsoFormatName = "PS3 ISO";

    public override IReadOnlyList<GuideStep>? BuildGuide() =>
    [
        new GuideStep("Browser.Content", () => Loc.S.GuidePs3BrowserContent, this, () => SourcePath != null),
        new GuideStep("Browser.Nav", () => Loc.S.GuidePs3BrowserNav),
        new GuideStep("Browser.List", () => Loc.S.GuidePs3BrowserList),
        new GuideStep("PS3.Browser.Rap", () => Loc.S.GuidePs3BrowserRap),
        new GuideStep("PS3.Browser.SaveMode", () => Loc.S.GuidePs3BrowserSaveMode),
        new GuideStep("Browser.Add", () => Loc.S.GuidePs3BrowserAdd),
        new GuideStep("Browser.Clear", () => Loc.S.GuidePs3BrowserClear),
        new GuideStep("Browser.Uncheck", () => Loc.S.GuidePs3BrowserUncheck),
        new GuideStep("Browser.SaveChecked", () => Loc.S.GuidePs3BrowserSaveChecked),
        new GuideStep("Browser.SaveAll", () => Loc.S.GuidePs3BrowserSaveAll)
    ];

    public bool SaveDecrypted
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
                OnPropertyChanged(nameof(SaveRaw));
        }
    } = true;

    public bool SaveRaw
    {
        get => !SaveDecrypted;
        set => SaveDecrypted = !value;
    }

    public string? RapPath
    {
        get;
        set
        {
            SetProperty(ref field, value);
            OnPropertyChanged(nameof(RapHintVisibility));
        }
    }

    public Visibility RapHintVisibility => string.IsNullOrWhiteSpace(RapPath) ? Visibility.Visible : Visibility.Collapsed;

    protected override string FormatName => "PS3 ISO/PKG";

    protected override string OpenFileFilter => "PS3 ISO/PKG (*.iso;*.pkg)|*.iso;*.pkg";

    protected override bool DecryptOnSave => SaveDecrypted;

    protected override bool IsSupported(string path)
    {
        string extension = Path.GetExtension(path);
        return extension.Equals(IsoExtension, StringComparison.OrdinalIgnoreCase) || extension.Equals(PkgExtension, StringComparison.OrdinalIgnoreCase);
    }

    protected override Task<IBrowserSession> OpenSessionAsync(string path) => Task.Run(() =>
    {
        bool isIso = Path.GetExtension(path).Equals(IsoExtension, StringComparison.OrdinalIgnoreCase);
        return isIso ? (IBrowserSession)IsoBrowserSession.Open(path, IsoFormatName) : Ps3PkgBrowserSession.Open(path);
    });

    protected override string? PrepareSave(IBrowserSession session, IReadOnlyList<BrowserFile> files, bool decrypted)
    {
        if (session is not Ps3PkgBrowserSession pkg)
            return null;

        pkg.RapPath = RapPath;

        return decrypted ? pkg.FindDecryptBlocker(files) : null;
    }
}