using RomForge.Core.UI.Command;
using RomForge.Core.UI.Guide;
using Common.Localization;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RomForge.Core.Services;
using N3DS.Core.Services;
using RomForge.Core.Models.N3DS;
using RomForge.Core.ViewModels;
using Common.Models;
using Common.Services;

namespace RomForge.ViewModels.N3DS;

public class TrimMainViewModel : ToolTabViewModel
{
    private CancellationTokenSource _cts = new();

    public ObservableCollection<TrimFileItem> FileItems { get; } = [];

    public bool IsTrimming { get; set { SetPropertyAndRequery(ref field, value); } }

    public override bool HasHelpKey => true;

    public override IReadOnlyList<GuideStep>? BuildGuide() =>
    [
        new GuideStep("N3DS.Trim.List", () => Loc.S.Guide3dsTrimList, this, () => FileItems.Count > 0, () => IsGuideDemoVisible = FileItems.Count == 0, () => IsGuideDemoVisible = false),
        new GuideStep("N3DS.Trim.Buttons", () => Loc.S.Guide3dsTrimButtons),
        new GuideStep("N3DS.Trim.Start", () => Loc.S.Guide3dsTrimStart)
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

    public Visibility HintVisibility => FileItems.Count == 0 && !IsGuideDemoVisible ? Visibility.Visible : Visibility.Collapsed;

    public ICommand RunCommand { get; }

    public event Action<TrimFileItem>? ScrollToItemRequested;

    public TrimMainViewModel()
    {
        RunCommand = new RelayCommand(async _ => await RunAsync(), _ => !IsTrimming && FileItems.Count > 0);
        CancelCommand = new RelayCommand(_ => _cts.Cancel(), _ => IsTrimming);
    }

    public async Task AddPaths(IEnumerable<string> paths)
    {
        var existing = FileItems.Select(f => f.FilePath).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var path in Utils.ExpandPaths(paths))
        {
            string ext = Path.GetExtension(path).TrimStart('.').ToLowerInvariant();

            if (ext is not ("3ds" or "cci"))
                continue;

            if (!existing.Add(path))
                continue;

            try
            {
                var result = await Task.Run(() => Core.Services.N3DS.Util.ParseFile(path));
                var (trimmedSize, isCard2) = await Task.Run(() => NcsdTrimmer.GetLayout(path));
                var vm = new TrimFileItem(path)
                {
                    TrimmedSizeBytes = trimmedSize,
                    IsCard2 = isCard2,
                    TitleId = result.Title!.TitleId,
                    ProductCode = result.ProductCode,
                    ShortDescription = result.ShortDescription,
                    Publisher = result.Publisher,
                    Crypto = result.Crypto
                };

                if (result?.IconPixels is not null)
                {
                    var bitmap = BitmapSource.Create(48, 48, 96, 96, PixelFormats.Bgr32, null, result.IconPixels, 48 * 4);

                    bitmap.Freeze();

                    vm.Icon = bitmap;
                }

                FileItems.Add(vm);

                for (int i = 0; i < FileItems.Count; i++)
                    FileItems[i].No = i + 1;
            }
            catch (Exception ex)
            {
                AppendLog(Loc.S.LogError(ex.Message), LogLevel.Error);
                await SoundPlayer.PlayErrorAsync();
            }
        }

        OnPropertyChanged(nameof(HintVisibility));
        CommandManager.InvalidateRequerySuggested();
    }

    public void RemoveItems(IEnumerable<TrimFileItem> items)
    {
        foreach (var item in items.ToList())
            FileItems.Remove(item);

        for (int i = 0; i < FileItems.Count; i++)
            FileItems[i].No = i + 1;

        OnPropertyChanged(nameof(HintVisibility));
    }

    public void ClearItems()
    {
        FileItems.Clear();
        OnPropertyChanged(nameof(HintVisibility));
    }

    private async Task RunAsync()
    {
        IsTrimming = true;

        _cts.Dispose();

        _cts = new CancellationTokenSource();

        ClearLog();

        using (BeginWork())
        {
            try
            {
                int totalCount = FileItems.Count;

                AppendLog(Loc.S.LogJobsStartingTrim(totalCount), LogLevel.Highlight);

                int cnt = 0;

                foreach (var item in FileItems)
                {
                    _cts.Token.ThrowIfCancellationRequested();

                    if (item.State is ItemStatus.Done or ItemStatus.Skipped)
                        continue;

                    if (item.IsCard2)
                    {
                        AppendLog(Loc.S.LogTrimSkippedCard2(item.FileName), LogLevel.Info);

                        item.State = ItemStatus.Skipped;

                        continue;
                    }

                    if (item.SavedSizeBytes <= 0)
                    {
                        AppendLog(Loc.S.LogAlreadyTrimmed(item.FileName), LogLevel.Info);

                        item.State = ItemStatus.Skipped;

                        continue;
                    }

                    item.Progress = 0;
                    item.State = ItemStatus.Trimming;

                    ScrollToItemRequested?.Invoke(item);

                    string outputPath = Path.Combine(item.Directory, $"{item.FileName}_trim.{item.Extension}");
                    outputPath = Utils.GetUniqueFilePath(outputPath);

                    try
                    {
                        await NcsdTrimmer.TrimAsync(item.FilePath, outputPath, item.TrimmedSizeBytes, (written, total) =>
                        {
                            item.Progress = total > 0 ? (int)(written * 100 / total) : 0;

                            MainViewModel.SetTaskbarProgress(item.Progress);
                        }, _cts.Token);

                        MainViewModel.SetTaskbarProgress(100);

                        item.Progress = 100;
                        item.State = ItemStatus.Done;

                        AppendLog(Loc.S.LogTrimResult(item.FileName, item.FileSize, item.TrimmedSize), LogLevel.Ok);

                        cnt++;
                    }
                    catch (OperationCanceledException)
                    {
                        DeletePartialOutput(outputPath);
                        MainViewModel.SetTaskbarProgress(0);
                        throw;
                    }
                    catch (Exception ex)
                    {
                        AppendLog(Loc.S.LogTrimFailed(item.FileName, ex.Message), LogLevel.Error);
                        await SoundPlayer.PlayErrorAsync();
                        MainViewModel.SetTaskbarProgress(100, System.Windows.Shell.TaskbarItemProgressState.Error);

                        item.State = ItemStatus.Failed;
                        item.Progress = 0;

                        DeletePartialOutput(outputPath);
                    }
                }

                if (cnt > 0)
                {
                    AppendLog(Loc.S.LogJobsCompleted(cnt), LogLevel.Ok);
                    await SoundPlayer.PlayCompleteAsync();
                    MainViewModel.SetTaskbarProgress(100);
                }
                else
                    AppendLog(Loc.S.LogNoSuccessfulJobs, LogLevel.Error);
            }
            catch (OperationCanceledException)
            {
                AppendLog(Loc.S.LogJobCancelled, LogLevel.Error);
                await SoundPlayer.PlayCancelAsync();

                foreach (var item in FileItems.Where(i => i.State is ItemStatus.Waiting or ItemStatus.Trimming))
                    item.State = ItemStatus.Cancelled;
            }
            catch (Exception ex)
            {
                AppendLog(Loc.S.LogError(ex.Message), LogLevel.Error);
                await SoundPlayer.PlayErrorAsync();

                foreach (var item in FileItems.Where(i => i.State is ItemStatus.Trimming))
                    item.State = ItemStatus.Failed;
            }
            finally
            {
                IsTrimming = false;

                CleanupTask();
            }
        }
    }

    private void DeletePartialOutput(string outputPath)
    {
        try
        {
            if (File.Exists(outputPath))
                File.Delete(outputPath);
        }
        catch (Exception ex)
        {
            AppendLog(Loc.S.LogDeleteIncompleteFailed(ex.Message), LogLevel.Error);
        }
    }
}
