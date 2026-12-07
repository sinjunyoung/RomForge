using CD.Core.Services.Readers;
using Common.Localization;
using CD.Core.Services.Writers;
using CHD.Core.Services;
using Common.Models;
using Common.Services;
using N3DS.Core.Services;
using RomForge.Core;
using RomForge.Core.Models.Compression;
using RomForge.Core.Services;
using RomForge.Core.Services.Compression;
using RomForge.Core.Services.Switch;
using RomForge.Core.UI.Command;
using RomForge.Core.UI.Guide;
using RomForge.Core.ViewModels;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using WiiGC.Core.Services;

namespace RomForge.ViewModels;

public class CompressMainViewModel : ToolTabViewModel
{
    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".iso", ".cue", ".gdi", ".ccd", ".chd",
        ".nsp", ".nsz", ".xci", ".xcz",
        ".gcm", ".wbfs", ".gcz", ".wia", ".rvz",
        ".3ds", ".cci", ".cia", ".zcci"
    };

    public ObservableCollection<FileItem> FileItems { get; } = [];    

    public bool UseCustomOutputPath
    {
        get => AppConfig.Instance.OutputFolders.UseCompressCustomOutputPath;
        set
        {
            if (value && string.IsNullOrWhiteSpace(AppConfig.Instance.OutputFolders.CompressOutputPath))
                AppConfig.Instance.OutputFolders.CompressOutputPath = AppDomain.CurrentDomain.BaseDirectory;

            AppConfig.Instance.OutputFolders.UseCompressCustomOutputPath = value;

            OnPropertyChanged();
            OnPropertyChanged(nameof(OutputPath));
        }
    }

    public string? OutputPath
    {
        get => AppConfig.Instance.OutputFolders.CompressOutputPath;
        set
        {
            AppConfig.Instance.OutputFolders.CompressOutputPath = value;

            OnPropertyChanged();
        }
    }

    public override string? HelpPageKey => "compression";

    public override IReadOnlyList<GuideStep>? BuildGuide() =>
    [
        new GuideStep("Compress.List", () => Loc.S.GuideCompressList, this, () => FileItems.Count > 0, () => IsGuideDemoVisible = FileItems.Count == 0, () => IsGuideDemoVisible = false),
        new GuideStep("Compress.Buttons", () => Loc.S.GuideCompressButtons),
        new GuideStep("Compress.Output", () => Loc.S.GuideCompressOutput),
        new GuideStep("Compress.Settings", () => Loc.S.GuideCompressSettings),
        new GuideStep("Compress.Start", () => Loc.S.GuideCompressStart)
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

    public ICommand BrowseOutputCommand { get; }

    public event Action<FileItem>? ScrollToItemRequested;
    public event Action? RunNavigatePackingSettings;

    public CompressMainViewModel()
    {
        RunCommand = new RelayCommand(async _ => await RunAsync(), _ => !IsLocked && FileItems.Count > 0);
        BrowseOutputCommand = new RelayCommand(_ => BrowseOutput());
        CancelCommand = new RelayCommand(_ => CancellationTokenSource?.Cancel(), _ => IsLocked);
    }

    public static string GetFileDialogFilter()
    {
        string wildcards = string.Join(";", SupportedExtensions.Select(ext => $"*{ext}"));
        return $"{Loc.S.FilterSupportedFiles}|{wildcards}|{Loc.S.FilterAllFiles}|*.*";
    }

    public void AddPaths(IEnumerable<string> paths)
    {
        var existing = FileItems.Select(f => f.FilePath).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var path in Utils.ExpandPaths(paths))
        {
            if (!SupportedExtensions.Contains(Path.GetExtension(path)))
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

    public void RunCompressSettings() => RunNavigatePackingSettings?.Invoke();

    private void BrowseOutput()
    {
        var dlg = new Ookii.Dialogs.Wpf.VistaFolderBrowserDialog
        {
            Description = Loc.S.ToolTipBrowseOutput,
            UseDescriptionForTitle = true
        };

        if (dlg.ShowDialog() == true)
            OutputPath = dlg.SelectedPath;
    }

    private string? ResolveOutputDir()
    {
        if (!UseCustomOutputPath || string.IsNullOrWhiteSpace(OutputPath))
            return null;

        Directory.CreateDirectory(OutputPath);

        return OutputPath;
    }

    private async Task RunAsync()
    {
        CancellationTokenSource?.Dispose();

        CancellationTokenSource = new CancellationTokenSource();

        ClearLog();

        string? outputDir = ResolveOutputDir();

        using (BeginWork())
        {
            try
            {
                int totalCount = FileItems.Count;

                AppendLog(Loc.S.LogJobsStarting(totalCount), LogLevel.Highlight);

                int cnt = 0;

                foreach (var item in FileItems)
                {
                    if (CancellationTokenSource.Token.IsCancellationRequested)
                    {
                        CancelRemainingItems();
                        break;
                    }

                    if (item.State is ItemStatus.Done or ItemStatus.Unsupported)
                        continue;

                    try
                    {
                        item.State = ItemStatus.Waiting;
                        item.Progress = 0;

                        var detected = FormatDetector.Detect(item.FilePath);

                        item.State = ItemStatus.Converting;

                        ScrollToItemRequested?.Invoke(item);

                        var progressHandler = new Progress<ProgressInfo>(p =>
                        {
                            item.Progress = p.Percent;
                            MainViewModel.SetTaskbarProgress(item.Progress);
                        });

                        void Log(string msg, LogLevel level, string? id) => AppendLog(msg, level);

                        var switchConfig = AppConfig.Instance.Switch;

                        switch (detected.Format)
                        {
                            case RomFormat.Nsp:
                                await NspCompressService.CompressAsync(item.FilePath, outputDir, switchConfig.CompressLevel, switchConfig.VerifyCompress, switchConfig.CompressionMode, progressHandler, Log, CancellationTokenSource.Token);
                                break;
                            case RomFormat.Xci:
                                await XciCompressService.CompressAsync(item.FilePath, outputDir, switchConfig.CompressLevel, switchConfig.VerifyCompress, switchConfig.CompressionMode, progressHandler, Log, CancellationTokenSource.Token);
                                break;
                            case RomFormat.Nsz:
                                await NspCompressService.DecompressAsync(item.FilePath, outputDir, progressHandler, Log, CancellationTokenSource.Token);
                                break;
                            case RomFormat.Xcz:
                                await XciCompressService.DecompressAsync(item.FilePath, outputDir, progressHandler, Log, CancellationTokenSource.Token);
                                break;
                            case RomFormat.Cci:
                                await Z3dsCompressor.CompressAsync(item.FilePath, outputDir, AppConfig.Instance.Azahar.CompressionMode, progressHandler, AppendLog, CancellationTokenSource.Token);
                                break;
                            case RomFormat.Cia:
                                await Z3dsCompressor.CompressFromCiaAsync(item.FilePath, outputDir, AppConfig.Instance.Azahar.CompressionMode, progressHandler, AppendLog, CancellationTokenSource.Token);
                                break;
                            case RomFormat.ZCci:
                                await Z3dsDecompressor.DecompressAsync(item.FilePath, outputDir, progressHandler, AppendLog, CancellationTokenSource.Token);
                                break;
                            case RomFormat.Ccd:
                                {
                                    AppendLog(Loc.S.LogItemCcdToBinCue(item.FileName), LogLevel.Info);

                                    var discReader = DiscImageReaderFactory.Resolve(item.FilePath);
                                    var discImage = discReader.Read(item.FilePath);
                                    var tempCuePath = await BinCueWriter.WriteAsync(discImage, outputDir ?? item.Directory, item.FileName, progressHandler, CancellationTokenSource.Token);
                                    var tempBinPath = Path.ChangeExtension(tempCuePath, ".bin");

                                    try
                                    {
                                        AppendLog(Loc.S.LogItemBinCueToChd(item.FileName), LogLevel.Info);

                                        FileConverter chdFromCcd = new(AppConfig.Instance.Chdman.Compression);

                                        chdFromCcd.LogMessage += (_, e) => AppendLog(e.Message, e.Level);

                                        var chdFromCcdResult = await chdFromCcd.ConvertFileAsync(tempCuePath, outputDir, progressHandler, null, CancellationTokenSource.Token);

                                        if (!chdFromCcdResult.Success)
                                            throw new InvalidOperationException(chdFromCcdResult.Message);
                                    }
                                    finally
                                    {
                                        if (File.Exists(tempCuePath))
                                            File.Delete(tempCuePath);

                                        if (File.Exists(tempBinPath))
                                            File.Delete(tempBinPath);
                                    }
                                }
                                break;
                            case RomFormat.Iso:
                            case RomFormat.Cue:
                            case RomFormat.Gdi:
                            case RomFormat.Chd:
                                {
                                    FileConverter chdConverter = new(AppConfig.Instance.Chdman.Compression);

                                    chdConverter.LogMessage += (_, e) => AppendLog(e.Message, e.Level);

                                    var chdResult = await chdConverter.ConvertFileAsync(item.FilePath, outputDir, progressHandler, null, CancellationTokenSource.Token);

                                    if (!chdResult.Success)
                                        throw new InvalidOperationException(chdResult.Message);
                                }
                                break;
                            case RomFormat.Rvz:
                            case RomFormat.Wii:
                            case RomFormat.Gcm:
                            case RomFormat.Gcz:
                            case RomFormat.Wbfs:
                            case RomFormat.Wia:
                                {
                                    DiscImageConverter converter = new();

                                    converter.LogMessage += (_, e) => AppendLog(e.Message, e.Level);
                                    converter.ProgressChanged += (s, e) => Application.Current.Dispatcher.Invoke(() => item.Progress = e.Progress);

                                    await converter.ConvertFileAsync(item.FilePath, outputDir, detected.Format.ToString(), detected.OutputExtension, AppConfig.Instance.WiiGC.CompressLevel, CancellationTokenSource.Token);
                                }
                                break;
                            case RomFormat.Unknown:
                            default:
                                item.State = ItemStatus.Unsupported;

                                AppendLog(Loc.S.LogItemUnsupportedFormat(item.FileName), LogLevel.Error);
                                await SoundPlayer.PlayErrorAsync();
                                continue;
                        }

                        item.Progress = 100;
                        item.State = ItemStatus.Done;
                        cnt++;
                    }
                    catch (OperationCanceledException)
                    {
                        AppendLog(Loc.S.LogJobCancelled, LogLevel.Error);
                        await SoundPlayer.PlayCancelAsync();
                        CancelRemainingItems();

                        break;
                    }
                    catch (Exception ex)
                    {
                        AppendLog(Loc.S.LogItemError(item.FileName, ex.Message), LogLevel.Error);
                        await SoundPlayer.PlayErrorAsync();
                        MainViewModel.SetTaskbarProgress(100, System.Windows.Shell.TaskbarItemProgressState.Error);

                        item.State = ItemStatus.Failed;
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
            finally
            {
                CleanupTask();
            }
        }
    }

    private void CancelRemainingItems()
    {
        foreach (var remainingItem in FileItems.Where(i => i.State is ItemStatus.Waiting or ItemStatus.Converting))
        {
            remainingItem.State = ItemStatus.Cancelled;
            remainingItem.Progress = 0;
        }
    }
}