using Common.Models;
using Common.Services;
using Common.Localization;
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

public class Lz4MergeMainViewModel : BatchToolTabViewModel
{
    private readonly Stopwatch _totalSw = new();

    private int _successCount;

    public string OutputPath { get; set { SetProperty(ref field, value); OnPropertyChanged(nameof(OutputHintVisibility)); AppConfig.Instance.OutputFolders.SwitchLz4MergeOutputPath = value; } } = string.Empty;

    public OutputFormat OutputFormat { get; set { SetProperty(ref field, value); } } = OutputFormat.NSP;

    public Visibility OutputHintVisibility => string.IsNullOrEmpty(OutputPath) ? Visibility.Visible : Visibility.Collapsed;

    public ICommand OpenWorkSpaceCommand { get; }

    public override bool HasHelpKey => true;

    public override IReadOnlyList<GuideStep>? BuildGuide()
    {
        var files = GuideFiles;

        GuideStep ListStep(string key, Func<string> text, INotifyPropertyChanged? source = null, Func<bool>? isCompleted = null) =>
            new(key, text, source, isCompleted, () => IsGuideDemoVisible = files == null || files.Count == 0, () => IsGuideDemoVisible = false);

        return
        [
            ListStep("Switch.Lz4.List", () => Loc.S.GuideSwitchLz4List, files, () => files?.Count > 0),
            ListStep("Switch.Lz4.ListButtons", () => Loc.S.GuideSwitchLz4ListButtons),
            ListStep("Switch.Lz4.Ratio", () => Loc.S.GuideSwitchLz4Ratio),
            new GuideStep("Switch.Lz4.Format", () => Loc.S.GuideSwitchLz4Format),
            new GuideStep("Switch.Lz4.Output", () => Loc.S.GuideSwitchLz4Output),
            new GuideStep("Switch.Lz4.Start", () => Loc.S.GuideSwitchLz4Start)
        ];
    }

    public ObservableCollection<GameFile>? GuideFiles { get; set; }

    public bool IsGuideDemoVisible { get; private set { SetProperty(ref field, value); } }

    public Lz4MergeMainViewModel()
    {
        OutputPath = string.IsNullOrWhiteSpace(AppConfig.Instance.OutputFolders.SwitchLz4MergeOutputPath) ? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "output") : AppConfig.Instance.OutputFolders.SwitchLz4MergeOutputPath;
        OpenWorkSpaceCommand = new RelayCommand(_ => ExecuteOpenWorkSpace());
    }

    public async Task StartAsync(IList<GameFile> gameFiles)
    {
        if (!ValidateInputs(gameFiles, out var inputPaths, out var outputDir, out string errorMsg))
        {
            AppendLog(errorMsg, LogLevel.Error);
            await SoundPlayer.PlayErrorAsync();
            return;
        }

        _totalSw.Restart();

        bool canceled = false;
        bool failed = false;

        using (BeginWork())
        {
            try
            {
                CancellationTokenSource = new CancellationTokenSource();

                var token = CancellationTokenSource.Token;
                int compressLevel = AppConfig.Instance.Switch.Lz4CompressLevel;
                var outputFormat = OutputFormat;
                bool hasNsz = outputFormat == OutputFormat.NSZ;
                var rowsByPath = gameFiles
                    .GroupBy(f => f.FilePath, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);
                var completedPaths = rowsByPath
                    .Where(p => p.Value.All(r => r.State == ItemStatus.Done))
                    .Select(p => p.Key)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);

                _successCount = 0;

                foreach (var file in gameFiles.Where(f => !completedPaths.Contains(f.FilePath)))
                {
                    file.Progress = 0;
                    file.State = ItemStatus.Waiting;
                    file.Lz4.ResetActual();
                }

                var results = await Task.Run(() => Lz4MergeService.RunAsync(inputPaths, outputDir, compressLevel, outputFormat, BeginBatch, paths => paths.All(completedPaths.Contains),
                    (paths, isBuild) => CreateJobProgress(rowsByPath, paths, isBuild, hasNsz), (paths, result) => FinishJob(rowsByPath, paths, result), (paths, outputPath) => ApplyActual(rowsByPath, paths, outputPath),
                    (msg, level) => AppendLog(msg, level), token), token);

                if (_successCount > 0)
                {
                    AppendLog(Loc.S.MainLogAllComplete( _totalSw.Elapsed.ToString(@"mm\:ss")), LogLevel.Ok);
                    await SoundPlayer.PlayCompleteAsync();
                    outputDir.OpenFolder();
                }
            }
            catch (OperationCanceledException)
            {
                canceled = true;

                AppendLog(Loc.S.LogJobCancelled, LogLevel.Error);

                foreach (var file in gameFiles.Where(f => f.State is not (ItemStatus.Done or ItemStatus.Failed or ItemStatus.Skipped)))
                {
                    file.State = ItemStatus.Cancelled;
                    file.Progress = 0;
                }

                await SoundPlayer.PlayCancelAsync();
            }
            catch (Exception ex)
            {
                failed = true;

                AppendLog(Loc.S.LogError(ex.Message), LogLevel.Error);
                await SoundPlayer.PlayErrorAsync();
            }
            finally
            {
                EndBatch(canceled, failed);
            }
        }
    }

    private Progress<ProgressInfo> CreateJobProgress(Dictionary<string, List<GameFile>> rowsByPath, IReadOnlyList<string> paths, bool isBuild, bool hasNsz)
    {
        var rows = SelectRows(rowsByPath, paths);
        var jobProgress = new Lz4JobProgress(isBuild, hasNsz);

        BatchItemStarted(paths);

        return Application.Current.Dispatcher.Invoke(() =>
        {
            foreach (var row in rows)
            {
                row.Progress = 0;
                row.State = ItemStatus.Converting;
                row.SetStatusText(jobProgress.Label);
            }

            return new Progress<ProgressInfo>(info =>
            {
                if (info.Percent < 0)
                    return;

                int overall = jobProgress.Update(info.Percent, info.Stage);

                foreach (var row in rows)
                {
                    row.Progress = info.Percent;
                    row.State = ItemStatus.Converting;
                    row.SetStatusText(jobProgress.Label);
                }

                BatchItemProgress(paths, overall);
            });
        });
    }

    private void FinishJob(Dictionary<string, List<GameFile>> rowsByPath, IReadOnlyList<string> paths, Lz4JobResult result)
    {
        if (result != Lz4JobResult.AlreadyDone)
        {
            if (result == Lz4JobResult.Done)
                _successCount++;

            var rows = SelectRows(rowsByPath, paths);

            Application.Current.Dispatcher.InvokeAsync(() =>
            {
                foreach (var row in rows)
                {
                    row.Progress = result == Lz4JobResult.Done ? 100 : 0;
                    row.State = result switch
                    {
                        Lz4JobResult.Done => ItemStatus.Done,
                        Lz4JobResult.Skipped => ItemStatus.Skipped,
                        _ => ItemStatus.Failed
                    };
                }
            });
        }

        BatchItemCompleted(paths, result != Lz4JobResult.Failed);
    }

    private static void ApplyActual(Dictionary<string, List<GameFile>> rowsByPath, IReadOnlyList<string> paths, string outputPath)
    {
        var info = new FileInfo(outputPath);

        if (!info.Exists)
            return;

        long outputBytes = info.Length;
        var rows = SelectRows(rowsByPath, paths).Distinct().ToList();

        if (rows.Count == 0)
            return;

        Application.Current.Dispatcher.InvokeAsync(() =>
        {
            long inputBytes = rows.Sum(r => r.FileSizeBytes);
            var baseRow = rows.FirstOrDefault(r => r.FileType.Contains('B')) ?? rows[0];

            foreach (var row in rows)
            {
                if (rows.Count == 1)
                    row.Lz4.ApplyActual(row.FileSizeBytes, outputBytes, Utils.FormatFileSize(outputBytes));
                else
                    row.Lz4.ApplyActual(inputBytes, outputBytes, row == baseRow ? Utils.FormatFileSize(outputBytes) : Loc.S.TabMerge);
            }
        });
    }

    private static List<GameFile> SelectRows(Dictionary<string, List<GameFile>> rowsByPath, IReadOnlyList<string> paths)
    {
        var rows = new List<GameFile>();

        foreach (var path in paths)
        {
            if (rowsByPath.TryGetValue(path, out var matched))
                rows.AddRange(matched);
        }

        return rows;
    }

    private bool ValidateInputs(IList<GameFile> gameFiles, out List<string> inputPaths, out string outputDir, out string errorMsg)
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

        path.OpenFolder();
    }
}