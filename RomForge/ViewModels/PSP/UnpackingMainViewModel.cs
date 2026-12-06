using RomForge.Core.UI.Command;
using Common.Localization;
using RomForge.Core.UI.Guide;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using RomForge.Core.Services;
using RomForge.Core.Models.PSP;
using RomForge.Core.Services.PSP;
using PSP.PBP.Enums;
using PSP.PBP.Services;
using RomForge.Core;
using RomForge.Core.ViewModels;
using Common.Models;
using Common.Services;

namespace RomForge.ViewModels.PSP;

public class UnpackingMainViewModel : ToolTabViewModel
{
    private CancellationTokenSource _cts = new();

    public ObservableCollection<PbpFileItem> FileItems { get; } = [];

    public bool IsConverting { get; set { SetProperty(ref field, value); CommandManager.InvalidateRequerySuggested(); } }

    public override string? HelpPageKey => "psp-pbp-restore";

    public override IReadOnlyList<GuideStep>? BuildGuide() =>
    [
        new GuideStep("Psp.Unpack.List", () => Loc.S.GuidePspUnpackList),
        new GuideStep("Psp.Unpack.Buttons", () => Loc.S.GuidePspButtons),
        new GuideStep("Psp.Unpack.Start", () => Loc.S.GuidePspUnpackStart)
    ];

    public Visibility HintVisibility => FileItems.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    public ICommand RunCommand { get; }

    public event Action<PbpFileItem>? ScrollToItemRequested;

    public UnpackingMainViewModel()
    {
        RunCommand = new RelayCommand(async _ => await RunAsync(), _ => !IsConverting && FileItems.Count > 0);
        CancelCommand = new RelayCommand(_ => _cts.Cancel(), _ => IsConverting);
    }

    public async Task AddPaths(IEnumerable<string> paths)
    {
        try
        {
            var existing = FileItems.Select(f => f.FilePath).ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var path in Utils.ExpandPaths(paths))
            {
                if (!existing.Add(path))
                    continue;

                var vm = new PbpFileItem(path);
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read);
                var reader = new PbpReader(stream);
                var meta = GameMetadataLookup.Find(reader.Discs[0].DiscID);

                vm.TitleName = meta?.ETitle;
                vm.TitleLocalName = meta?.LTitle;
                vm.Languages = meta?.Languages ?? [];
                vm.TitleId = string.Join(", ", reader.Discs.Select(d => d.DiscID));

                if (PbpReader.TryGetResourceStream(ResourceType.ICON0, stream, out var iconStream))
                    vm.Icon = iconStream?.ToBitmapImage();

                FileItems.Add(vm);

                for (int i = 0; i < FileItems.Count; i++)
                    FileItems[i].No = i + 1;

                OnPropertyChanged(nameof(HintVisibility));
                CommandManager.InvalidateRequerySuggested();
            }
        }
        catch(Exception ex)
        {
            AppendLog(Loc.S.LogError(ex.Message), LogLevel.Error);
            await SoundPlayer.PlayErrorAsync();
        }
    }

    public void RemoveItems(IEnumerable<PbpFileItem> items)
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

                AppendLog(Loc.S.LogJobsStartingUnpack(totalCount), LogLevel.Highlight);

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

                    var progressHandler = new Progress<ProgressInfo>(p => { item.Progress = p.Percent; });
                    string inputExt = item.Extension;

                    try
                    {
                        _cts.Token.ThrowIfCancellationRequested();

                        if (File.Exists(item.FilePath))
                        {
                            var unpacker = new PbpUnpacker
                            {
                                OnNotify = msg => AppendLog(msg),
                                OnProgress = percent => item.Progress = percent
                            };

                            string outputDir = Path.GetDirectoryName(item.FilePath)!;

                            await unpacker.UnpackAsync(item.FilePath, outputDir, true, _cts.Token);
                        }

                        item.Progress = 100;
                        MainViewModel.SetTaskbarProgress(100);
                        item.State = ItemStatus.Done;
                        cnt++;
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
                IsConverting = false;

                CleanupTask();
            }
        }
    }
}