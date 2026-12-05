using Common.Localization;
using Common.Models;
using Common.Services;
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

namespace RomForge.ViewModels.N3DS;

public class BundleUnpackViewModel : ToolTabViewModel
{
    private CancellationTokenSource _cts = new();

    public ObservableCollection<BundleArchiveItem> FileItems { get; } = [];

    public bool IsUnpacking { get; set { SetPropertyAndRequery(ref field, value); } }

    public Visibility HintVisibility => FileItems.Count == 0 && !IsGuideDemoVisible ? Visibility.Visible : Visibility.Collapsed;

    public override bool HasHelpKey => true;

    public override IReadOnlyList<GuideStep>? BuildGuide() =>
    [
        new GuideStep("N3DS.BundleUnpack.List", () => Loc.S.Guide3dsBundleUnpackList, this, () => FileItems.Count > 0, () => IsGuideDemoVisible = FileItems.Count == 0, () => IsGuideDemoVisible = false),
        new GuideStep("N3DS.BundleUnpack.Buttons", () => Loc.S.Guide3dsBundleUnpackButtons),
        new GuideStep("N3DS.BundleUnpack.Start", () => Loc.S.Guide3dsBundleUnpackStart)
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

    public event Action<BundleArchiveItem>? ScrollToItemRequested;

    public BundleUnpackViewModel()
    {
        RunCommand = new RelayCommand(async _ => await RunAsync(), _ => !IsUnpacking && FileItems.Count > 0);
        CancelCommand = new RelayCommand(_ => _cts.Cancel(), _ => IsUnpacking);
    }

    public async Task AddPaths(IEnumerable<string> paths)
    {
        var existing = FileItems.Select(f => f.FilePath).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var path in Utils.ExpandPaths(paths).Where(BundleFormat.IsBundleExtension))
        {
            if (!existing.Add(path))
                continue;

            try
            {
                var entries = await BundleExtractor.ReadEntriesAsync(path);

                FileItems.Add(new BundleArchiveItem(path)
                {
                    EntryCount = entries.Count(e => e.Name != BundleFormat.MetadataEntryName)
                });
            }
            catch (InvalidDataException)
            {
                AppendLog(Loc.S.ErrBundleInvalid(Path.GetFileName(path)), LogLevel.Error);
                await SoundPlayer.PlayErrorAsync();
            }
            catch (Exception ex)
            {
                AppendLog(Loc.S.LogError(ex.Message), LogLevel.Error);
                await SoundPlayer.PlayErrorAsync();
            }
        }

        Renumber();
    }

    public void RemoveItems(IEnumerable<BundleArchiveItem> items)
    {
        foreach (var item in items.ToList())
            FileItems.Remove(item);

        Renumber();
    }

    public void ClearItems()
    {
        FileItems.Clear();

        Renumber();
    }

    private void Renumber()
    {
        for (int i = 0; i < FileItems.Count; i++)
            FileItems[i].No = i + 1;

        OnPropertyChanged(nameof(HintVisibility));
        CommandManager.InvalidateRequerySuggested();
    }

    private async Task RunAsync()
    {
        IsUnpacking = true;

        _cts.Dispose();

        _cts = new CancellationTokenSource();

        ClearLog();

        using (BeginWork())
        {
            try
            {
                AppendLog(Loc.S.LogJobsStartingUnpack(FileItems.Count), LogLevel.Highlight);

                int cnt = 0;

                foreach (var item in FileItems)
                {
                    _cts.Token.ThrowIfCancellationRequested();

                    if (item.State is ItemStatus.Done)
                        continue;

                    item.Progress = 0;
                    item.State = ItemStatus.Converting;

                    ScrollToItemRequested?.Invoke(item);

                    var progress = new Progress<ProgressInfo>(p =>
                    {
                        item.Progress = p.Percent;
                        MainViewModel.SetTaskbarProgress(p.Percent);
                    });

                    try
                    {
                        string folder = Utils.GetUniqueFolderPath(Path.Combine(item.Directory, item.FileName));

                        await BundleExtractor.ExtractAsync(item.FilePath, folder, progress, AppendLog, _cts.Token);

                        item.Progress = 100;
                        item.State = ItemStatus.Done;
                        cnt++;

                        AppendLog(Loc.S.LogBundleUnpackDone(folder, item.EntryCount), LogLevel.Ok);
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        AppendLog(Loc.S.LogConvertFailed($"{item.FileName}.{item.Extension}", ex.Message), LogLevel.Error);
                        await SoundPlayer.PlayErrorAsync();
                        MainViewModel.SetTaskbarProgress(100, System.Windows.Shell.TaskbarItemProgressState.Error);

                        item.State = ItemStatus.Failed;
                        item.Progress = 0;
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
                IsUnpacking = false;

                CleanupTask();
            }
        }
    }
}
