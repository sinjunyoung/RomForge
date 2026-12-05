using RomForge.Core.Models.N3DS;
using Common.Localization;
using Common.Models;
using N3DS.Core.Services;
using RomForge.Core.UI.Guide;
using RomForge.Core.ViewModels;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RomForge.ViewModels.N3DS;

public class InstallMainViewModel : ToolTabViewModel
{
    public static readonly HashSet<string> SupportedExtensions = [".3ds", ".cia", ".cci", ".zcci"];

    public static readonly HashSet<string> AddableExtensions = [.. SupportedExtensions, ".bcci", ".bcia"];

    public ObservableCollection<TitleViewModel> Items { get; } = [];

    public override string? HelpPageKey => "3ds-pc-install";

    public override IReadOnlyList<GuideStep>? BuildGuide() =>
    [
        new GuideStep("N3DS.Install.List", () => Loc.S.Guide3dsInstallList, this, () => Items.Count > 0, () => IsGuideDemoVisible = Items.Count == 0, () => IsGuideDemoVisible = false),
        new GuideStep("N3DS.Install.Buttons", () => Loc.S.Guide3dsInstallButtons),
        new GuideStep("N3DS.Install.Start", () => Loc.S.Guide3dsInstallStart)
    ];

    public bool IsGuideDemoVisible
    {
        get;
        private set
        {
            SetProperty(ref field, value);
            OnPropertyChanged(nameof(HintVisibility));
        }
    }

    public Visibility HintVisibility => Items.Count == 0 && !IsGuideDemoVisible ? Visibility.Visible : Visibility.Collapsed;

    public bool IsNotInstalling => !IsInstalling;

    public bool IsInstalling { get; set { SetProperty(ref field, value); OnPropertyChanged(nameof(IsNotInstalling)); } }

    public async Task AddFiles(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            string fullPath = Path.GetFullPath(path);
            string ext = Path.GetExtension(fullPath).ToLowerInvariant();

            if (!AddableExtensions.Contains(ext) || Items.Any(f => f.FilePath == fullPath))
                continue;

            if (BundleFormat.IsBundleExtension(fullPath))
            {
                await AddBundle(fullPath);
                continue;
            }

            var result = await Task.Run(() => Core.Services.N3DS.Util.ParseFile(fullPath));

            Items.Add(CreateItem(result, path, null));
            OnPropertyChanged(nameof(HintVisibility));
        }
    }

    private async Task AddBundle(string bundlePath)
    {
        var entries = await BundleExtractor.ReadEntriesAsync(bundlePath);
        var children = new List<TitleViewModel>();

        foreach (var entry in entries.Where(e => e.Name != BundleFormat.MetadataEntryName))
        {
            string entryExt = Path.GetExtension(entry.Name).ToLowerInvariant();

            if (!SupportedExtensions.Contains(entryExt))
            {
                AppendLog(Loc.S.ErrUnsupportedFormat(entryExt), LogLevel.Error);
                continue;
            }

            var result = await Task.Run(() => Core.Services.N3DS.Util.ParseBundleEntryAsync(bundlePath, entry));

            children.Add(CreateItem(result, bundlePath, entry.Name));
        }

        if (children.Count == 0)
            return;

        var main = children[0];
        var header = new TitleViewModel
        {
            Title = main.Title,
            FilePath = bundlePath,
            IsBundleHeader = true,
            ProductCode = main.ProductCode,
            ShortDescription = Path.GetFileName(bundlePath),
            Publisher = main.Publisher,
            AvailableLanguages = [],
            Crypto = main.Crypto,
            Icon = main.Icon
        };

        foreach (var child in children)
        {
            child.BundleHeader = header;
            header.BundleChildren.Add(child);
        }

        Items.Add(header);

        foreach (var child in children)
            Items.Add(child);

        OnPropertyChanged(nameof(HintVisibility));
    }

    private static TitleViewModel CreateItem(TitleParseResult result, string filePath, string? entryName)
    {
        var vm = new TitleViewModel()
        {
            Title = result.Title!,
            FilePath = filePath,
            EntryName = entryName,
            ProductCode = result.ProductCode,
            ShortDescription = result.ShortDescription,
            Publisher = result.Publisher,
            AvailableLanguages = result.AvailableLanguages,
            Crypto = result.Crypto
        };

        if (result?.IconPixels is not null)
        {
            var bitmap = BitmapSource.Create(48, 48, 96, 96, PixelFormats.Bgr32, null, result?.IconPixels, 48 * 4);
            bitmap.Freeze();
            vm.Icon = bitmap;
        }

        return vm;
    }

    public void RemoveItems(IEnumerable<TitleViewModel> items)
    {
        foreach (var item in items.ToList())
        {
            if (item.IsBundleHeader)
            {
                foreach (var child in item.BundleChildren)
                    Items.Remove(child);

                Items.Remove(item);
                continue;
            }

            Items.Remove(item);

            var header = item.BundleHeader;

            if (header is null)
                continue;

            header.BundleChildren.Remove(item);

            if (header.BundleChildren.Count == 0)
                Items.Remove(header);
            else
            {
                header.RefreshBundleSummary();
            }
        }

        OnPropertyChanged(nameof(HintVisibility));
    }

    public void Clear()
    {
        Items.Clear();
        OnPropertyChanged(nameof(HintVisibility));
    }

    public static string GetFileDialogFilter()
    {
        string wildcards = string.Join(";", AddableExtensions.Select(ext => $"*{ext}"));
        return $"{Loc.S.FilterSupportedFiles}|{wildcards}|{Loc.S.FilterAllFiles}|*.*";
    }
}