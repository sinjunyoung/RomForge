using Common.Localization;
using Common.Models;
using Common.Services;
using RomForge.Core.Services.PSVita;
using RomForge.Core.UI.Guide;
using System.IO;
using System.Windows;
using Vita.Core.Models;
using Vita.Core.Services;

namespace RomForge.ViewModels.PSVita;

public class PkgBrowserMainViewModel : FileBrowserViewModelBase
{
    private string? _autoLicense;

    public override bool HasHelpKey => true;

    public override IReadOnlyList<GuideStep>? BuildGuide() =>
    [
        new GuideStep("Browser.Content", () => Loc.S.GuideVitaBrowserContent, this, () => SourcePath != null),
        new GuideStep("Browser.Nav", () => Loc.S.GuideVitaBrowserNav),
        new GuideStep("Browser.List", () => Loc.S.GuideVitaBrowserList),
        new GuideStep("Vita.Browser.License", () => Loc.S.GuideVitaBrowserLicense),
        new GuideStep("Vita.Browser.SaveMode", () => Loc.S.GuideVitaBrowserSaveMode),
        new GuideStep("Browser.Add", () => Loc.S.GuideVitaBrowserAdd),
        new GuideStep("Browser.Clear", () => Loc.S.GuideVitaBrowserClear),
        new GuideStep("Browser.Uncheck", () => Loc.S.GuideVitaBrowserUncheck),
        new GuideStep("Browser.SaveChecked", () => Loc.S.GuideVitaBrowserSaveChecked),
        new GuideStep("Browser.SaveAll", () => Loc.S.GuideVitaBrowserSaveAll)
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

    public string? License
    {
        get;
        set
        {
            SetProperty(ref field, value);
            OnPropertyChanged(nameof(LicenseHintVisibility));
        }
    }

    public Visibility LicenseHintVisibility => string.IsNullOrWhiteSpace(License) ? Visibility.Visible : Visibility.Collapsed;

    protected override string FormatName => "PKG";

    protected override string OpenFileFilter => "PKG (*.pkg)|*.pkg";

    protected override bool DecryptOnSave => SaveDecrypted;

    protected override bool IsSupported(string path) => string.Equals(Path.GetExtension(path), ".pkg", StringComparison.OrdinalIgnoreCase);

    protected override Task<IBrowserSession> OpenSessionAsync(string path) => Task.Run<IBrowserSession>(() => PkgBrowserSession.Open(path));

    protected override async Task OnSessionOpenedAsync(string path, IBrowserSession session)
    {
        var pkg = (PkgBrowserSession)session;
        string? linked = await Task.Run(() => ResolveLicense(path, pkg.Probe));

        ApplyAutoLicense(linked, pkg.Probe?.TitleId);
    }

    protected override string? PrepareSave(IBrowserSession session, IReadOnlyList<BrowserFile> files, bool decrypted)
    {
        if (decrypted && files.Any(f => f.IsEncrypted) && string.IsNullOrWhiteSpace(License))
            return Loc.S.ErrPkgBrowserLicenseRequired;

        ((PkgBrowserSession)session).License = License;

        return null;
    }

    private static string? ResolveLicense(string path, PkgProbeResult? probe)
    {
        if (probe is null)
            return null;

        try
        {
            string? license = LicenseResolver.Resolve(null, path, probe.Category, probe.TitleId, probe.ContentIdSuffix);

            if (!string.IsNullOrEmpty(license))
                return license;

            return probe.Category == ContentCategory.Patch ? NPSService.Instance.GetGroup(probe.TitleId)?.App?.ZRif : null;
        }
        catch
        {
            return null;
        }
    }

    private void ApplyAutoLicense(string? linked, string? titleId)
    {
        bool replaceable = string.IsNullOrWhiteSpace(License) || License == _autoLicense;

        if (!replaceable)
            return;

        License = string.IsNullOrWhiteSpace(linked) ? null : linked;
        _autoLicense = License;

        if (License is not null)
            AppendLog(Loc.S.LogPkgBrowserLicenseLinked(titleId), LogLevel.Info);
    }
}
