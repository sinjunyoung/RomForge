using Common.Localization;
using Common.Models;
using Common.Services;
using N3DS.Core.Enums;
using N3DS.Core.Services;
using RomForge.Core.Models.N3DS;
using RomForge.Core.Services;
using RomForge.Core.UI.Command;
using RomForge.Core.UI.Guide;
using RomForge.Core.ViewModels;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RomForge.ViewModels.N3DS;

public class BundlePackViewModel : ToolTabViewModel
{
    private CancellationTokenSource _cts = new();

    public ObservableCollection<BundleFileItem> FileItems { get; } = [];

    public bool IsPacking { get; set { SetPropertyAndRequery(ref field, value); } }

    public Visibility HintVisibility => FileItems.Count == 0 && !IsGuideDemoVisible ? Visibility.Visible : Visibility.Collapsed;

    public override bool HasHelpKey => true;

    public override IReadOnlyList<GuideStep>? BuildGuide() =>
    [
        new GuideStep("N3DS.BundlePack.List", () => Loc.S.Guide3dsBundlePackList, this, () => FileItems.Count > 0, () => IsGuideDemoVisible = FileItems.Count == 0, () => IsGuideDemoVisible = false),
        new GuideStep("N3DS.BundlePack.Buttons", () => Loc.S.Guide3dsBundlePackButtons),
        new GuideStep("N3DS.BundlePack.Start", () => Loc.S.Guide3dsBundlePackStart)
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

    public ICommand RunCommand { get; }

    public BundlePackViewModel()
    {
        RunCommand = new RelayCommand(async _ => await RunAsync(), _ => !IsPacking && FileItems.Count > 0);
        CancelCommand = new RelayCommand(_ => _cts.Cancel(), _ => IsPacking);
    }

    public async Task AddPaths(IEnumerable<string> paths)
    {
        var existing = FileItems.Select(f => f.FilePath).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var path in Utils.ExpandPaths(paths).Where(BundleFormat.IsSourceExtension))
        {
            if (!existing.Add(path))
                continue;

            if (FileItems.Count >= BundleFormat.MaxSourceCount)
            {
                AppendLog(Loc.S.LogBundleFileLimit(BundleFormat.MaxSourceCount), LogLevel.Error);
                break;
            }

            if (!BundleFormat.IsCia(path) && FileItems.Any(i => !i.IsCia))
            {
                AppendLog(Loc.S.LogBundleSingleMainOnly(Path.GetFileName(path)), LogLevel.Error);
                continue;
            }

            try
            {
                var result = await Task.Run(() => Core.Services.N3DS.Util.ParseFile(path));
                var item = new BundleFileItem(path)
                {
                    TitleId = result.Title!.TitleId,
                    ShortDescription = result.ShortDescription,
                    Publisher = result.Publisher
                };

                if (result.IconPixels is not null)
                {
                    var bitmap = BitmapSource.Create(48, 48, 96, 96, PixelFormats.Bgr32, null, result.IconPixels, 48 * 4);

                    bitmap.Freeze();

                    item.Icon = bitmap;
                }

                FileItems.Add(item);
            }
            catch (Exception ex)
            {
                AppendLog(Loc.S.LogError(ex.Message), LogLevel.Error);
                await SoundPlayer.PlayErrorAsync();
            }
        }

        RefreshOrder();
    }

    public void RemoveItems(IEnumerable<BundleFileItem> items)
    {
        foreach (var item in items.ToList())
            FileItems.Remove(item);

        RefreshOrder();
    }

    public void ClearItems()
    {
        FileItems.Clear();

        RefreshOrder();
    }

    private static int TypeRank(BundleFileItem item) => item.Type switch
    {
        TitleType.Application => 0,
        TitleType.SystemApplication => 1,
        TitleType.Patch => 2,
        TitleType.DlcContent => 3,
        _ => 4
    };

    private void RefreshOrder()
    {
        var ordered = FileItems.OrderBy(i => i.IsCia ? 1 : 0).ThenBy(TypeRank).ToList();

        for (int i = 0; i < ordered.Count; i++)
        {
            int current = FileItems.IndexOf(ordered[i]);

            if (current != i)
                FileItems.Move(current, i);
        }

        for (int i = 0; i < FileItems.Count; i++)
        {
            FileItems[i].No = i + 1;
            FileItems[i].IsMain = i == 0;
        }

        OnPropertyChanged(nameof(HintVisibility));
        CommandManager.InvalidateRequerySuggested();
    }

    private void UpdateItemProgress(int overallPercent, long[] starts, long total)
    {
        double position = overallPercent / 100.0 * total;

        for (int i = 0; i < FileItems.Count; i++)
        {
            long size = FileItems[i].FileSizeBytes;

            FileItems[i].Progress = size <= 0 ? 100 : (int)Math.Clamp((position - starts[i]) / size * 100, 0, 100);
        }
    }

    private async Task RunAsync()
    {
        IsPacking = true;

        _cts.Dispose();

        _cts = new CancellationTokenSource();

        ClearLog();

        using (BeginWork())
        {
            try
            {
                var main = FileItems[0];
                string outputPath = Utils.GetUniqueFilePath(Path.Combine(main.Directory, main.FileName + BundleFormat.ResolveBundleExtension(main.FilePath)));
                var sources = FileItems.Select(i => new BundleSource(i.FilePath, i.TitleId!, i.ShortDescription)).ToList();

                long[] starts = new long[FileItems.Count];
                long total = 0;

                for (int i = 0; i < FileItems.Count; i++)
                {
                    starts[i] = total;
                    total += FileItems[i].FileSizeBytes;
                }

                foreach (var item in FileItems)
                {
                    item.Progress = 0;
                    item.State = ItemStatus.Converting;
                }

                AppendLog(Loc.S.LogBundlePackStarting(Path.GetFileName(outputPath)), LogLevel.Highlight);

                var progress = new Progress<ProgressInfo>(p =>
                {
                    UpdateItemProgress(p.Percent, starts, total);
                    MainViewModel.SetTaskbarProgress(p.Percent);
                });

                await BundleBuilder.BuildAsync(outputPath, sources, progress, AppendLog, _cts.Token);

                foreach (var item in FileItems)
                {
                    item.Progress = 100;
                    item.State = ItemStatus.Done;
                }

                MainViewModel.SetTaskbarProgress(100);

                AppendLog(Loc.S.LogBundlePackDone(outputPath), LogLevel.Ok);
                await SoundPlayer.PlayCompleteAsync();
            }
            catch (OperationCanceledException)
            {
                AppendLog(Loc.S.LogJobCancelled, LogLevel.Error);
                await SoundPlayer.PlayCancelAsync();
                MainViewModel.SetTaskbarProgress(0);

                foreach (var item in FileItems)
                {
                    item.Progress = 0;
                    item.State = ItemStatus.Cancelled;
                }
            }
            catch (Exception ex)
            {
                AppendLog(Loc.S.LogError(ex.Message), LogLevel.Error);
                await SoundPlayer.PlayErrorAsync();
                MainViewModel.SetTaskbarProgress(100, System.Windows.Shell.TaskbarItemProgressState.Error);

                foreach (var item in FileItems)
                {
                    item.Progress = 0;
                    item.State = ItemStatus.Failed;
                }
            }
            finally
            {
                IsPacking = false;

                CleanupTask();
            }
        }
    }
}
