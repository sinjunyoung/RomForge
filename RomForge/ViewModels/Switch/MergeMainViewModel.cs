using Common.Models;
using Common.Services;
using Common.Localization;
using NSW.Core;
using RomForge.Core;
using RomForge.Core.Models.Switch;
using RomForge.Core.Services;
using RomForge.Core.Services.Switch;
using RomForge.Core.UI.Command;
using RomForge.Core.UI.Guide;
using RomForge.Core.ViewModels.Switch;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;

namespace RomForge.ViewModels.Switch;

public class MergeMainViewModel : ProgressToolTabViewModel
{
    private readonly Stopwatch _totalSw = new();

    public string OutputPath { get; set { SetProperty(ref field, value); OnPropertyChanged(nameof(OutputHintVisibility)); AppConfig.Instance.OutputFolders.SwitchMergeOutputPath = value; } } = string.Empty;

    public OutputFormat OutputFormat { get; set { SetProperty(ref field, value); } } = OutputFormat.NSP;

    public MergeMode MergeMode { get; set { SetProperty(ref field, value); } } = MergeMode.ByTitleId;

    public Visibility OutputHintVisibility => string.IsNullOrEmpty(OutputPath) ? Visibility.Visible : Visibility.Collapsed;

    public ICommand OpenWorkSpaceCommand { get; }

    public MergeMainViewModel()
    {
        OutputPath = string.IsNullOrWhiteSpace(AppConfig.Instance.OutputFolders.SwitchMergeOutputPath) ? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "output") : AppConfig.Instance.OutputFolders.SwitchMergeOutputPath;
        OpenWorkSpaceCommand = new RelayCommand(_ => ExecuteOpenWorkSpace());
    }

    public async Task MergeAsync(IList<GameFile> gameFiles)
    {
        if (!ValidateMergeInputs(gameFiles, out var inputPaths, out var outputDir, out string errorMsg))
        {
            AppendLog(errorMsg, LogLevel.Error);
            await SoundPlayer.PlayErrorAsync();
            return;
        }

        if (!Directory.Exists(outputDir))
            Directory.CreateDirectory(outputDir);

        _totalSw.Restart();
        using (BeginWork())
        {
            try
            {
                CancellationTokenSource = new CancellationTokenSource();

                var progress = BuildProgressReporter();
                bool useCompression = OutputFormat is OutputFormat.NSZ or OutputFormat.XCZ;
                bool asXci = OutputFormat is OutputFormat.XCI or OutputFormat.XCZ;
                var config = AppConfig.Instance.Switch;
                var keySet = KeySetProvider.Instance.KeySet!.Clone();
                var results = new List<string>();
                bool mergeAll = MergeMode == MergeMode.AllInOne;
                void Log(string msg, LogLevel level, string? id) => AppendLog(msg, level);

                List<string> output =
                    asXci
                    ? (mergeAll
                        ? await XciMergeService.RunMergeSingle(inputPaths, outputDir, useCompression, config.CompressLevel, config.CompressionMode, config.VerifyCompress, config.ForceKeyGen0, keySet.Clone(), progress, Log, CancellationTokenSource.Token)
                        : await XciMergeService.RunMergeAll(inputPaths, outputDir, useCompression, config.CompressLevel, config.CompressionMode, config.VerifyCompress, config.ForceKeyGen0, keySet.Clone(), progress, Log, CancellationTokenSource.Token))
                    : (mergeAll
                        ? await NspMergeService.RunMergeSingle(inputPaths, outputDir, useCompression, config.CompressLevel, config.CompressionMode, config.VerifyCompress, config.ForceKeyGen0, keySet.Clone(), progress, Log, CancellationTokenSource.Token)
                        : await NspMergeService.RunMergeAll(inputPaths, outputDir, useCompression, config.CompressLevel, config.CompressionMode, config.VerifyCompress, config.ForceKeyGen0, keySet.Clone(), progress, Log, CancellationTokenSource.Token));

                results.AddRange(output);

                if (results?.Count > 0)
                {
                    AppendLog(Loc.S.MainLogAllComplete( _totalSw.Elapsed.ToString(@"mm\:ss")), LogLevel.Ok);
                    AppendLog(Loc.S.MainMsgDone);
                    await SoundPlayer.PlayCompleteAsync();
                    outputDir.OpenFolder();
                }
            }
            catch (OperationCanceledException)
            {
                AppendLog(Loc.S.LogMergeCancelled, LogLevel.Error);
                await SoundPlayer.PlayCancelAsync();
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
    }

    public override string? HelpPageKey => "switch-merge";

    public override IReadOnlyList<GuideStep>? BuildGuide()
    {
        var files = GuideFiles;

        GuideStep ListStep(string key, Func<string> text, INotifyPropertyChanged? source = null, Func<bool>? isCompleted = null) =>
            new(key, text, source, isCompleted, () => IsGuideDemoVisible = files == null || files.Count == 0, () => IsGuideDemoVisible = false);

        return
        [
            ListStep("Switch.Merge.List", () => Loc.S.GuideSwitchMergeList, files, () => files?.Count > 0),
            ListStep("Switch.Merge.ListButtons", () => Loc.S.GuideSwitchMergeListButtons),
            new GuideStep("Switch.Merge.Mode", () => Loc.S.GuideSwitchMergeMode),
            new GuideStep("Switch.Merge.Format", () => Loc.S.GuideSwitchMergeFormat),
            new GuideStep("Switch.Merge.Output", () => Loc.S.GuideSwitchMergeOutput),
            new GuideStep("Switch.Merge.Start", () => Loc.S.GuideSwitchMergeStart)
        ];
    }

    public ObservableCollection<GameFile>? GuideFiles { get; set; }

    public bool IsGuideDemoVisible { get; private set { SetProperty(ref field, value); } }

    private bool ValidateMergeInputs(IList<GameFile> gameFiles, out List<string> inputPaths, out string outputDir, out string errorMsg)
    {
        inputPaths = [];
        outputDir = string.Empty;
        errorMsg = string.Empty;

        if (gameFiles.Any(f => f.IsKeyMissing))
        {
            errorMsg = Loc.S.MainErrNoKeys;
            return false;
        }

        outputDir = OutputPath?.Trim() ?? string.Empty;

        if (string.IsNullOrEmpty(outputDir))
        {
            errorMsg = Loc.S.MainErrNoOutput;
            return false;
        }

        inputPaths = [.. gameFiles.Select(f => f.FilePath)];

        return true;
    }

    private void ExecuteOpenWorkSpace()
    {
        var path = OutputPath?.Trim();

        if (string.IsNullOrEmpty(path) || !Directory.Exists(path))
            return;

        path?.OpenFolder();
    }
}