using PSP.Core.Models;
using Common.Localization;
using RomForge.Core.UI.Guide;
using PSP.Core.Services;
using RomForge.Core;
using RomForge.Core.UI.Command;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using RomForge.Core.Services;
using RomForge.Core.Models.PSP;
using RomForge.Core.ViewModels;
using Common.Models;
using Common.Services;

namespace RomForge.ViewModels.PSP;

public class ConverterViewModel : ToolTabViewModel
{
    private CancellationTokenSource _cts = new();
    private readonly CsoService _csoService = new();

    private static readonly HashSet<string> SupportedExtensions = [".iso", ".cso", ".zso", ".chd"];

    public ObservableCollection<FileItem> FileItems { get; } = [];

    public bool IsConverting { get; set { SetPropertyAndRequery(ref field, value); } }

    public override string? HelpPageKey => "psp-format";

    public override IReadOnlyList<GuideStep>? BuildGuide() =>
    [
        new GuideStep("Psp.Converter.List", () => Loc.S.GuidePspConverterList),
        new GuideStep("Psp.Converter.Buttons", () => Loc.S.GuidePspButtons),
        new GuideStep("Psp.Converter.Start", () => Loc.S.GuidePspConverterStart)
    ];

    public Visibility HintVisibility => FileItems.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    public ICommand RunCommand { get; }

    public event Action<FileItem>? ScrollToItemRequested;

    public ConverterViewModel()
    {
        RunCommand = new RelayCommand(async _ => await RunAsync(), _ => !IsConverting && FileItems.Count > 0);
        CancelCommand = new RelayCommand(_ => _cts.Cancel(), _ => IsConverting);
    }

    public void AddPaths(IEnumerable<string> paths)
    {
        var existing = FileItems.Select(f => f.FilePath).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var path in Utils.ExpandPaths(paths))
        {
            if (!SupportedExtensions.Contains(Path.GetExtension(path).ToLowerInvariant()))
                continue;

            if (!existing.Add(path))
                continue;

            var item = new FileItem(path);

            FileItems.Add(item);

            for (int i = 0; i < FileItems.Count; i++)
                FileItems[i].No = i + 1;
        }

        OnPropertyChanged(nameof(HintVisibility));
        CommandManager.InvalidateRequerySuggested();
    }

    public void RemoveItems(IEnumerable<FileItem> items)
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
        IsConverting = true;

        _cts.Dispose();

        _cts = new CancellationTokenSource();

        ClearLog();

        using (BeginWork())
        {
            try
            {
                int totalCount = FileItems.Count;

                AppendLog(Loc.S.LogJobsStartingConvert(totalCount), LogLevel.Highlight);

                int cnt = 0;

                foreach (var item in FileItems)
                {
                    _cts.Token.ThrowIfCancellationRequested();

                    if (item.State is ItemStatus.Done or ItemStatus.Unsupported)
                        continue;

                    item.State = ItemStatus.Waiting;
                    item.Progress = 0;
                    MainViewModel.SetTaskbarProgress(0);
                    item.State = ItemStatus.Converting;

                    ScrollToItemRequested?.Invoke(item);

                    var progressHandler = new Progress<ProgressInfo>(p => item.Progress = p.Percent);
                    string inputExt = item.Extension.ToLowerInvariant();
                    string outputExt = item.SelectedTargetFormat.ToLowerInvariant();
                    string outPath = Path.ChangeExtension(item.FilePath, outputExt);

                    outPath = Utils.GetUniqueFilePath(outPath);

                    try
                    {
                        switch ((inputExt, outputExt))
                        {
                            case ("iso", "cso"):
                                await using (var input = File.OpenRead(item.FilePath))
                                await using (var output = File.Create(outPath))
                                    await CsoService.CompressAsync(input, output, progress: progressHandler, ct: _cts.Token);
                                break;

                            case ("iso", "zso"):
                                await using (var input = File.OpenRead(item.FilePath))
                                await using (var output = File.Create(outPath))
                                    await CsoService.CompressAsync(input, output, magic: CsoHeader.MagicZSO, isLz4: true, progress: progressHandler, ct: _cts.Token);
                                break;

                            case ("iso", "chd"):
                                await _csoService.CompressToChdAsync(item.FilePath, outPath, AppConfig.Instance.Chdman.Compression, progressHandler, _cts.Token);
                                break;

                            case ("cso", "iso"):
                            case ("zso", "iso"):
                                await using (var input = File.OpenRead(item.FilePath))
                                await using (var output = File.Create(outPath))
                                    await CsoService.DecompressAsync(input, output, progressHandler, _cts.Token);
                                break;

                            case ("cso", "zso"):
                                await using (var input = File.OpenRead(item.FilePath))
                                await using (var output = File.Create(outPath))
                                    await CsoService.TranscodeAsync(input, output, targetMagic: CsoHeader.MagicZSO, targetIsLz4: true, progress: progressHandler, ct: _cts.Token);
                                break;

                            case ("zso", "cso"):
                                await using (var input = File.OpenRead(item.FilePath))
                                await using (var output = File.Create(outPath))
                                    await CsoService.TranscodeAsync(input, output, targetMagic: CsoHeader.MagicCSO, targetIsLz4: false, progress: progressHandler, ct: _cts.Token);
                                break;

                            case ("cso", "chd"):
                            case ("zso", "chd"):
                                await _csoService.CompressCsoToChdAsync(item.FilePath, outPath, progressHandler, AppConfig.Instance.Chdman.Compression, _cts.Token);
                                break;

                            case ("chd", "iso"):
                                await _csoService.ExtractChdToIsoAsync(item.FilePath, outPath, progressHandler, _cts.Token);
                                break;

                            case ("chd", "cso"):
                                await using (var output = File.Create(outPath))
                                    await CsoService.CompressFromChdAsync(item.FilePath, output, version: 1, progress: progressHandler, ct: _cts.Token);
                                break;

                            case ("chd", "zso"):
                                await using (var output = File.Create(outPath))
                                    await CsoService.CompressFromChdAsync(item.FilePath, output, magic: CsoHeader.MagicZSO, isLz4: true, progress: progressHandler, ct: _cts.Token);
                                break;

                            default:
                                throw new NotSupportedException(Loc.S.ErrUnsupportedConversion(inputExt, outputExt));
                        }

                        item.Progress = 100;
                        MainViewModel.SetTaskbarProgress(100);
                        item.State = ItemStatus.Done;                        
                        cnt++;
                    }
                    catch (OperationCanceledException)
                    {
                        if (File.Exists(outPath))
                        {
                            try { File.Delete(outPath); } catch { }
                        }
                        throw;
                    }
                    catch (Exception ex)
                    {
                        if (File.Exists(outPath))
                        {
                            try { File.Delete(outPath); } catch { }
                        }

                        AppendLog(Loc.S.LogConvertFailed(item.FileName, ex.Message), LogLevel.Error);
                        await SoundPlayer.PlayErrorAsync();
                        item.State = ItemStatus.Failed;
                        item.Progress = 0;
                        MainViewModel.SetTaskbarProgress(0);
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
                MainViewModel.SetTaskbarProgress(0);

                foreach (var item in FileItems.Where(i => i.State is ItemStatus.Waiting or ItemStatus.Converting))
                    item.State = ItemStatus.Cancelled;
            }
            catch (Exception ex)
            {
                AppendLog(Loc.S.LogError(ex.Message), LogLevel.Error);
                await SoundPlayer.PlayErrorAsync();
                MainViewModel.SetTaskbarProgress(100, System.Windows.Shell.TaskbarItemProgressState.Error);

                foreach (var item in FileItems.Where(i => i.State is ItemStatus.Converting))
                    item.State = ItemStatus.Failed;
            }
            finally
            {
                IsConverting = false;

                CleanupTask();
            }
        }
    }
}