using Common.Localization;
using Common.Models;
using Common.Services;
using RomForge.Core;
using RomForge.Core.Models.PS3;
using RomForge.Core.Services;
using RomForge.Core.Services.PS3;
using RomForge.Core.UI.Command;
using RomForge.Core.UI.Guide;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;

namespace RomForge.ViewModels.PS3;

public class RepackMainViewModel : ProgressToolTabViewModel
{
    private BuildMode? _currentMode;

    public ObservableCollection<Ps3RepackEntry> Entries { get; } = [];

    public Ps3RepackEntry? SelectedEntry { get; set { SetProperty(ref field, value); OnPropertyChanged(nameof(HasSelection)); } }

    public bool HasSelection => SelectedEntry != null;

    public string OutputPath { get; set { SetProperty(ref field, value); OnPropertyChanged(nameof(OutputHintVisibility)); AppConfig.Instance.OutputFolders.Ps3RepackOutputPath = value; } } = string.Empty;

    public Visibility OutputHintVisibility => string.IsNullOrEmpty(OutputPath) ? Visibility.Visible : Visibility.Collapsed;

    public Visibility EntriesHintVisibility => Entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    public bool IsUnpackRunning => IsLocked && _currentMode == BuildMode.UnpackOnly;

    public bool IsRebuildRunning => IsLocked && _currentMode == BuildMode.RebuildOnly;

    public bool IsFullRunning => IsLocked && _currentMode == BuildMode.FullProcess;

    public bool UnpackEnabled => !IsLocked || _currentMode == BuildMode.UnpackOnly;

    public bool RebuildEnabled => !IsLocked || _currentMode == BuildMode.RebuildOnly;

    public bool StartEnabled => !IsLocked || _currentMode == BuildMode.FullProcess;

    public ICommand RemoveSelectedCommand { get; }

    public ICommand RemoveAllCommand { get; }

    public ICommand BrowseOutputCommand { get; }

    public override IReadOnlyList<GuideStep>? BuildGuide() =>
    [
        new GuideStep("PS3.Repack.List", () => Loc.S.GuidePs3RepackList),
        new GuideStep("PS3.Repack.ListButtons", () => Loc.S.GuidePs3RepackListButtons),
        new GuideStep("PS3.Repack.Output", () => Loc.S.GuidePs3RepackOutput),
        new GuideStep("PS3.Repack.Key", () => Loc.S.GuidePs3RepackKey),
        new GuideStep("PS3.Repack.Patch", () => Loc.S.GuidePs3RepackPatch),
        new GuideStep("PS3.Repack.Unpack", () => Loc.S.GuidePs3RepackUnpack),
        new GuideStep("PS3.Repack.Rebuild", () => Loc.S.GuidePs3RepackRebuild),
        new GuideStep("PS3.Repack.Start", () => Loc.S.GuidePs3RepackStart)
    ];

    public RepackMainViewModel()
    {
        OutputPath = string.IsNullOrWhiteSpace(AppConfig.Instance.OutputFolders.Ps3RepackOutputPath) ? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "output") : AppConfig.Instance.OutputFolders.Ps3RepackOutputPath;
        RemoveSelectedCommand = new RelayCommand(_ => RemoveSelected(), _ => HasSelection);
        RemoveAllCommand = new RelayCommand(_ => Entries.Clear(), _ => Entries.Count > 0);
        BrowseOutputCommand = new RelayCommand(_ => BrowseOutput());
        CancelCommand = new RelayCommand(_ => Cancel());
        Entries.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(EntriesHintVisibility));
            Ps3EntryListOrganizer.RefreshKeyEditability(Entries);
        };
    }

    public async Task AddDroppedItemAsync(string path)
    {
        if (Entries.Any(e => string.Equals(e.FilePath, path, StringComparison.OrdinalIgnoreCase)))
            return;

        if (!File.Exists(path) || !Ps3RepackService.IsSupportedExtension(path))
        {
            AppendLog(Loc.S.ErrPs3RepackUnsupportedInput(Path.GetFileName(path)), LogLevel.Error);
            await SoundPlayer.PlayErrorAsync();
            return;
        }

        try
        {
            var entry = await Ps3RepackService.PeekAsync(path, CancellationToken.None);

            entry.PropertyChanged += OnEntryPropertyChanged;

            if (Ps3EntryListOrganizer.Add(Entries, entry, AppendLog) && entry.Role is Ps3TitleRole.Base or Ps3TitleRole.Update)
                await RunValidationAsync(ct => Ps3RepackService.ValidateUpdateAsync([.. Entries], AppendLog, ct));
        }
        catch (Exception ex)
        {
            AppendLog(Loc.S.LogAddFailed(path, ex.Message), LogLevel.Error);
            await SoundPlayer.PlayErrorAsync();
        }
    }

    public async Task StartAsync(BuildMode mode)
    {
        if (!Validate(mode, out string error))
        {
            AppendLog(error, LogLevel.Error);
            await SoundPlayer.PlayErrorAsync();
            return;
        }

        _currentMode = mode;

        try
        {
            using (BeginWork())
            {
                NotifyButtonStates();

                try
                {
                    CancellationTokenSource?.Dispose();

                    CancellationTokenSource = new CancellationTokenSource();

                    await ExecuteAsync(mode, CancellationTokenSource.Token);
                }
                finally
                {
                    _currentMode = null;

                    CleanupTask();
                }
            }
        }
        finally
        {
            NotifyButtonStates();
        }
    }

    private async Task ExecuteAsync(BuildMode mode, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();

        try
        {
            Directory.CreateDirectory(OutputPath);

            var progress = BuildProgressReporter();

            switch (mode)
            {
                case BuildMode.UnpackOnly:
                    await Ps3RepackService.UnpackAsync([.. Entries], OutputPath, progress, AppendLog, ct);
                    break;
                case BuildMode.RebuildOnly:
                    await Ps3RepackService.RebuildAsync(Ps3RepackService.ScanUnpacked(OutputPath), [.. Entries], OutputPath, progress, AppendLog, ct);
                    break;
                case BuildMode.FullProcess:
                    await Ps3RepackService.StreamAsync([.. Entries], OutputPath, progress, AppendLog, ct);
                    break;
            }

            ProgressPercent = "100%";

            AppendLog(Loc.S.LogDoneTotalTime(sw.Elapsed.ToString(@"mm\:ss")), LogLevel.Ok);
            await SoundPlayer.PlayCompleteAsync();
            OutputPath.OpenFolder();
        }
        catch (OperationCanceledException)
        {
            AppendLog(Loc.S.LogJobCancelled, LogLevel.Error);
            await SoundPlayer.PlayCancelAsync();
            MainViewModel.SetTaskbarProgress(0);
        }
        catch (Exception ex)
        {
            AppendLog(Loc.S.LogError(ex.Message), LogLevel.Error);
            await SoundPlayer.PlayErrorAsync();
            MainViewModel.SetTaskbarProgress(100, System.Windows.Shell.TaskbarItemProgressState.Error);
        }
        finally
        {
            CleanupTask();
        }
    }

    private bool Validate(BuildMode mode, out string error)
    {
        error = string.Empty;

        if (mode != BuildMode.RebuildOnly && Entries.Count == 0)
        {
            error = Loc.S.ErrAddAtLeastOneTitle;
            return false;
        }

        if (string.IsNullOrEmpty(OutputPath))
        {
            error = Loc.S.ErrSelectWorkFolder;
            return false;
        }

        if (mode == BuildMode.RebuildOnly && Ps3RepackService.ScanUnpacked(OutputPath).Count == 0)
        {
            error = Loc.S.ErrNoUnpackedData;
            return false;
        }

        return true;
    }

    private void NotifyButtonStates()
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            OnPropertyChanged(nameof(IsUnpackRunning));
            OnPropertyChanged(nameof(IsRebuildRunning));
            OnPropertyChanged(nameof(IsFullRunning));
            OnPropertyChanged(nameof(UnpackEnabled));
            OnPropertyChanged(nameof(RebuildEnabled));
            OnPropertyChanged(nameof(StartEnabled));
        });
    }

    private async void OnEntryPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(Ps3RepackEntry.PatchPath) || sender is not Ps3RepackEntry { PatchPath.Length: > 0 } entry)
            return;

        await RunValidationAsync(ct => Ps3RepackService.ValidatePatchAsync(entry, [.. Entries], AppendLog, ct));
    }

    private async Task RunValidationAsync(Func<CancellationToken, Task> validation)
    {
        if (IsLocked)
            return;

        _currentMode = BuildMode.FullProcess;

        try
        {
            using (BeginWork())
            {
                NotifyButtonStates();

                try
                {
                    CancellationTokenSource?.Dispose();

                    CancellationTokenSource = new CancellationTokenSource();
                    ProgressLabel = Loc.S.ProgressAnalyzingPatchInfo;

                    await validation(CancellationTokenSource.Token);
                }
                catch (OperationCanceledException)
                {
                    AppendLog(Loc.S.LogJobCancelled, LogLevel.Error);
                }
                finally
                {
                    _currentMode = null;

                    CleanupTask();
                }
            }
        }
        finally
        {
            NotifyButtonStates();
        }
    }

    private void RemoveSelected()
    {
        if (SelectedEntry is not null)
            Entries.Remove(SelectedEntry);
    }

    private void BrowseOutput()
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = Loc.S.DialogSelectWorkFolder };

        if (dlg.ShowDialog() == true)
            OutputPath = dlg.FolderName;
    }
}