using Common.Models;
using Common.Localization;
using Common.Services;
using RomForge.Core;
using RomForge.Core.Models.WiiU;
using RomForge.Core.Services;
using RomForge.Core.Services.WiiU;
using RomForge.Core.UI.Command;
using RomForge.Core.UI.Guide;
using RomForge.Core.ViewModels;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using WiiU.Core.Services;

namespace RomForge.ViewModels.WiiU;

public class ConverterMainViewModel : ToolTabViewModel
{
    private static readonly HashSet<string> SupportedExtensions = [".wud", ".wux", ".wua"];

    private static string KeysPath => WiiUKeyLocator.KeysPath;

    private CancellationTokenSource _cts = new();

    public ObservableCollection<FileItem> FileItems { get; } = [];

    public bool IsConverting { get; set { SetPropertyAndRequery(ref field, value); } }

    public string? OutputPath
    {
        get;
        set
        {
            SetProperty(ref field, value);
            OnPropertyChanged(nameof(OutputHintVisibility));
            AppConfig.Instance.OutputFolders.WiiUConvertOutputPath = value;
        }
    }

    public override string? HelpPageKey => "wiiu-format";

    public override IReadOnlyList<GuideStep>? BuildGuide() =>
    [
        new GuideStep("WiiU.Converter.List", () => Loc.S.GuideWiiUConverterList, this, () => FileItems.Count > 0, () => IsGuideDemoVisible = FileItems.Count == 0, () => IsGuideDemoVisible = false),
        new GuideStep("WiiU.Converter.Output", () => Loc.S.GuideWiiUConverterOutput),
        new GuideStep("WiiU.Converter.Buttons", () => Loc.S.GuideWiiUConverterButtons),
        new GuideStep("WiiU.Converter.Start", () => Loc.S.GuideWiiUConverterStart)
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

    public Visibility OutputHintVisibility => string.IsNullOrEmpty(OutputPath) ? Visibility.Visible : Visibility.Collapsed;

    public ICommand RunCommand { get; }

    public ICommand BrowseOutputCommand { get; }

    public event Action<FileItem>? ScrollToItemRequested;

    public ConverterMainViewModel()
    {
        OutputPath = string.IsNullOrWhiteSpace(AppConfig.Instance.OutputFolders.WiiUConvertOutputPath) ? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "output") : AppConfig.Instance.OutputFolders.WiiUConvertOutputPath;
        RunCommand = new RelayCommand(async _ => await RunAsync(), _ => !IsConverting && FileItems.Count > 0);
        CancelCommand = new RelayCommand(_ => _cts.Cancel(), _ => IsConverting);
        BrowseOutputCommand = new RelayCommand(async _ => await BrowseOutput());
    }

    public async Task AddPaths(IEnumerable<string> paths)
    {
        var existing = FileItems.Select(f => f.FilePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var resolvedPaths = new List<string>();

        foreach (var path in paths)
        {
            if (Directory.Exists(path))
            {
                if (IsGameFolder(path))
                    resolvedPaths.Add(path);
                else
                    CollectValidPaths(path, resolvedPaths);
            }
            else if (File.Exists(path))
                resolvedPaths.Add(path);
        }

        foreach (var path in resolvedPaths)
        {
            bool isFolder = Directory.Exists(path);

            if (!isFolder && !SupportedExtensions.Contains(Path.GetExtension(path).ToLowerInvariant()))
                continue;

            if (!existing.Add(path))
                continue;

            var item = new FileItem(path);

            if (string.IsNullOrEmpty(item.SelectedTargetFormat))
                continue;

            await LoadMetadataAsync(item);

            FileItems.Add(item);

            for (int i = 0; i < FileItems.Count; i++)
                FileItems[i].No = i + 1;
        }

        OnPropertyChanged(nameof(HintVisibility));
        CommandManager.InvalidateRequerySuggested();
    }

    private static bool IsGameFolder(string dir)
    {
        try
        {
            return Directory.Exists(Path.Combine(dir, "code")) || Directory.Exists(Path.Combine(dir, "meta")) || Directory.Exists(Path.Combine(dir, "content"));
        }
        catch
        {
            return false;
        }
    }

    private static void CollectValidPaths(string currentDir, List<string> results)
    {
        try
        {
            foreach (var file in Directory.GetFiles(currentDir))
            {
                if (SupportedExtensions.Contains(Path.GetExtension(file).ToLowerInvariant()))
                    results.Add(file);
            }

            foreach (var subDir in Directory.GetDirectories(currentDir))
            {
                if (IsGameFolder(subDir))
                    results.Add(subDir);
                else
                    CollectValidPaths(subDir, results);
            }
        }
        catch (UnauthorizedAccessException) { }
        catch (Exception) { }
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

    private static async Task LoadMetadataAsync(FileItem item)
    {
        try
        {
            if (Directory.Exists(item.FilePath))
            {
                await Task.Run(() =>
                {
                    using ITitleSource source = item.Extension == "wup" ? new WupTitleSource(item.FilePath) : new FolderTitleSource(item.FilePath);
                    item.TitleIdHex = source.TitleIdHex;
                    item.TitleVersion = source.TitleVersion;
                    var meta = item.Extension == "wup" ? MetadataExtractor.ExtractFromTitleSource(source) : MetadataExtractor.ExtractFromFolder(item.FilePath);

                    ApplyMetadata(item, meta);
                });
            }
            else
            {
                var meta = await MetadataExtractor.Extract(item.FilePath, KeysPath);

                ApplyMetadata(item, meta);

                await Task.Run(() =>
                {
                    var sources = Converter.OpenSources(item.FilePath, KeysPath);

                    try
                    {
                        if (sources.Count > 0)
                        {
                            item.TitleIdHex = sources[0].TitleIdHex;
                            item.TitleVersion = sources[0].TitleVersion;
                        }
                    }
                    finally
                    {
                        foreach (var s in sources)
                            s.Dispose();
                    }
                });
            }
        }
        catch { }
    }

    private static void ApplyMetadata(FileItem item, ExtractorMetadata? meta)
    {
        if (meta is null)
            return;

        item.TitleName = meta.Title;

        if (meta.Image is { Length: > 0 } pngBytes)
            item.Icon = TryLoadIcon(pngBytes);
    }

    private static BitmapImage? TryLoadIcon(byte[] pngBytes)
    {
        try
        {
            return pngBytes.ToBitmapImage();
        }
        catch
        {
            return null;
        }
    }

    private async Task RunAsync()
    {
        if (string.IsNullOrEmpty(OutputPath))
        {
            AppendLog(Loc.S.HintSelectOutput, LogLevel.Error);
            await SoundPlayer.PlayErrorAsync();
            return;
        }

        IsConverting = true;

        _cts.Dispose();

        _cts = new CancellationTokenSource();

        ClearLog();

        using (BeginWork())
        {
            try
            {
                Directory.CreateDirectory(OutputPath);

                await Task.Run(async () =>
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

                        try
                        {
                            ConvertOne(item, _cts.Token);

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
                            AppendLog(Loc.S.LogConvertFailed(item.FileName, ex.Message), LogLevel.Error);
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

                }, _cts.Token);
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

    private void ConvertOne(FileItem item, CancellationToken ct)
    {
        var sources = Converter.OpenSources(item.FilePath, KeysPath);

        try
        {
            string? outputRoot = OutputPath;
            int total = sources.Count;

            for (int i = 0; i < sources.Count; i++)
            {
                ct.ThrowIfCancellationRequested();

                var source = sources[i];
                string outputName = Converter.BuildOutputName(source, item.TitleName);

                void OnFileProgress(int done, int totalFiles, string label)
                {
                    int subPercent = totalFiles > 0 ? (int)(done * 100.0 / totalFiles) : 100;
                    item.Progress = (int)(((i * 100.0) + subPercent) / total);
                }

                switch (item.SelectedTargetFormat)
                {
                    case "WUP":
                        {
                            string outFolder = Utils.GetUniqueFolderPath(Path.Combine(outputRoot!, $"{outputName} [WUP]"));
                            Converter.ConvertToWup(source, outFolder, OnFileProgress, ct);
                            break;
                        }

                    case "Loadiine":
                        {
                            string outFolder = Utils.GetUniqueFolderPath(Path.Combine(outputRoot!, $"{outputName} [Loadiine]"));
                            Converter.ConvertToLoadiine(source, outFolder, OnFileProgress, ct);
                            break;
                        }

                    case "WUA":
                        {
                            string outFile = Utils.GetUniqueFilePath(Path.Combine(outputRoot!, $"{outputName}.wua"));
                            Converter.ConvertToWua(source, outFile, OnFileProgress, ct);
                            break;
                        }

                    default:
                        throw new NotSupportedException(Loc.S.ErrUnsupportedFormat(item.SelectedTargetFormat));
                }
            }
        }
        finally
        {
            foreach (var s in sources)
                s.Dispose();
        }
    }

    private async Task BrowseOutput()
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = Loc.S.ToolTipBrowseOutput };

        if (dlg.ShowDialog() == true)
            OutputPath = dlg.FolderName;

        await Task.CompletedTask;
    }
}