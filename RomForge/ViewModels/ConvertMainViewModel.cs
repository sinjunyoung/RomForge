using CD.Core.Services.Readers;
using Common.Localization;
using CD.Core.Services.Writers;
using CHD.Core.Services;
using Common.Models;
using Common.Services;
using N3DS.Core.Crypto;
using N3DS.Core.Models;
using N3DS.Core.Services;
using PSP.Core.Models;
using PSP.Core.Services;
using PSP.PBP.Enums;
using PSP.PBP.Services;
using RomForge.Core;
using RomForge.Core.Interfaces;
using RomForge.Core.Models.CD;
using RomForge.Core.Models.Compression;
using RomForge.Core.Models.PSP;
using RomForge.Core.Models.Switch;
using RomForge.Core.Services;
using RomForge.Core.Services.Compression;
using RomForge.Core.Services.PSP;
using RomForge.Core.Services.Switch;
using RomForge.Core.Services.WiiU;
using RomForge.Core.UI.Command;
using RomForge.Core.UI.Guide;
using RomForge.Core.ViewModels;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using WiiGC.Core.Services;
using WiiU.Core.Services;

namespace RomForge.ViewModels;

public class ConvertMainViewModel : ToolTabViewModel
{
    public static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".nsp", ".xci", ".nsz", ".xcz",
        ".cci", ".cia", ".3ds", ".zcci",
        ".wud", ".wux", ".wua",
        ".mds", ".ccd",
        ".pbp",
        ".iso", ".cue", ".gdi", ".chd",
        ".gcm", ".wbfs", ".gcz", ".wia", ".rvz",
        ".cso", ".zso",
    };

    private static string KeysPath => WiiUKeyLocator.KeysPath;

    private string? _outputDir;
    private CancellationTokenSource _cts = new();

    public ObservableCollection<object> FileItems { get; } = [];    

    public bool UseCustomOutputPath
    {
        get => AppConfig.Instance.OutputFolders.UseConvertCustomOutputPath;
        set
        {
            if (value && string.IsNullOrWhiteSpace(AppConfig.Instance.OutputFolders.ConvertOutputPath))
                AppConfig.Instance.OutputFolders.ConvertOutputPath = AppDomain.CurrentDomain.BaseDirectory;

            AppConfig.Instance.OutputFolders.UseConvertCustomOutputPath = value;

            OnPropertyChanged();
            OnPropertyChanged(nameof(OutputPath));
        }
    }

    public string? OutputPath { get => AppConfig.Instance.OutputFolders.ConvertOutputPath; set {  AppConfig.Instance.OutputFolders.ConvertOutputPath = value; OnPropertyChanged(); } }

    public override IReadOnlyList<GuideStep>? BuildGuide() =>
    [
        new GuideStep("Convert.List", () => Loc.S.GuideConvertList, this, () => FileItems.Count > 0, () => IsGuideDemoVisible = FileItems.Count == 0, () => IsGuideDemoVisible = false),
        new GuideStep("Convert.Buttons", () => Loc.S.GuideConvertButtons),
        new GuideStep("Convert.Output", () => Loc.S.GuideConvertOutput),
        new GuideStep("Convert.Start", () => Loc.S.GuideConvertStart)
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

    public event Action<object>? ScrollToItemRequested;

    public event EventHandler? RunNavigateCerts;

    public ConvertMainViewModel()
    {
        RunCommand = new RelayCommand(async _ => await RunAsync(), _ => !IsLocked && FileItems.Count > 0);
        CancelCommand = new RelayCommand(_ => _cts.Cancel(), _ => IsLocked);
        BrowseOutputCommand = new RelayCommand(_ => BrowseOutput());
    }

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

    private string? ResolveCustomOutputDir()
    {
        if (!UseCustomOutputPath || string.IsNullOrWhiteSpace(OutputPath))
            return null;

        Directory.CreateDirectory(OutputPath);

        return OutputPath;
    }

    public async Task AddPaths(IEnumerable<string> paths)
    {
        var existing = FileItems
            .Select(GetFilePath)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var newItems = new List<object>();

        foreach (var path in ExpandPaths(paths))
        {
            if (!existing.Add(path))
                continue;

            var item = CreateItem(path);

            if (item is null)
                continue;

            FileItems.Add(item);
            newItems.Add(item);
        }

        Renumber();
        OnPropertyChanged(nameof(HintVisibility));
        CommandManager.InvalidateRequerySuggested();

        foreach (var item in newItems)
            await ProbeMetadataAsync(item);
    }

    public void RemoveItems(IEnumerable<object> items)
    {
        foreach (var item in items.ToList())
            FileItems.Remove(item);

        Renumber();
        OnPropertyChanged(nameof(HintVisibility));
    }

    public void ClearItems()
    {
        FileItems.Clear();
        OnPropertyChanged(nameof(HintVisibility));
    }

    private void Renumber()
    {
        for (int i = 0; i < FileItems.Count; i++)
            ((IProgressTrackable)FileItems[i]).No = i + 1;
    }

    private static string GetFilePath(object item) => item switch
    {
        FileItemBase f => f.FilePath,
        _ => string.Empty
    };

    private static object? CreateItem(string path)
    {
        var ext = Directory.Exists(path) ? string.Empty : Path.GetExtension(path).TrimStart('.').ToLowerInvariant();

        switch (ext)
        {
            case "nsp":
            case "xci":
            case "nsz":
            case "xcz":
                var sw = new ConverterFileItem(path);
                return sw.SelectedTargetFormat == string.Empty ? null : sw;
            case "cci":
            case "3ds":
            case "cia":
            case "zcci":
                var ds = new Core.Models.N3DS.FileItem(path);
                return string.IsNullOrEmpty(ds.SelectedTargetFormat) ? null : ds;
            case "wud":
            case "wux":
            case "wua":
                return new Core.Models.WiiU.FileItem(path);
            case "mds":
            case "ccd":
                return new ConvertFileItem(path);
            case "pbp":
                return new PbpFileItem(path);
            case "iso":
            case "cue":
            case "gdi":
            case "chd":
            case "gcm":
            case "wbfs":
            case "gcz":
            case "wia":
            case "rvz":
            case "cso":
            case "zso":
                var disc = new DiscConvertFileItem(path);
                return disc.AvailableFormats.Count == 0 ? null : disc;
            default:
                if (Directory.Exists(path))
                {
                    var wiiu = new Core.Models.WiiU.FileItem(path);
                    return string.IsNullOrEmpty(wiiu.SelectedTargetFormat) ? null : wiiu;
                }
                return null;
        }
    }

    private static async Task ProbeMetadataAsync(object item)
    {
        try
        {
            switch (item)
            {
                case Core.Models.N3DS.FileItem ds:
                    {
                        var result = await Task.Run(() => Core.Services.N3DS.Util.ParseFile(ds.FilePath));

                        ds.TitleId = result.Title!.TitleId;
                        ds.ProductCode = result.ProductCode;
                        ds.ShortDescription = result.ShortDescription;
                        ds.Publisher = result.Publisher;
                        ds.Crypto = result.Crypto;

                        if (result.IconPixels is not null)
                        {
                            var bitmap = BitmapSource.Create(48, 48, 96, 96, System.Windows.Media.PixelFormats.Bgr32, null, result.IconPixels, 48 * 4);

                            bitmap.Freeze();

                            ds.Icon = bitmap;
                        }
                    }
                    break;
                case Core.Models.WiiU.FileItem wu:
                    await Task.Run(() =>
                    {
                        if (Directory.Exists(wu.FilePath))
                        {
                            using ITitleSource source = wu.Extension == "wup" ? new WupTitleSource(wu.FilePath) : new FolderTitleSource(wu.FilePath);

                            wu.TitleIdHex = source.TitleIdHex;
                            wu.TitleVersion = source.TitleVersion;

                            var folderMeta = wu.Extension == "wup" ? MetadataExtractor.ExtractFromTitleSource(source) : MetadataExtractor.ExtractFromFolder(wu.FilePath);

                            if (folderMeta is not null)
                                wu.TitleName = folderMeta.Title;
                        }
                    });

                    if (!Directory.Exists(wu.FilePath))
                    {
                        var meta = await MetadataExtractor.Extract(wu.FilePath, KeysPath);

                        if (meta is not null)
                            wu.TitleName = meta.Title;
                    }

                    break;
                case ConvertFileItem cd:
                    var trackCount = await Task.Run(() =>
                    {
                        var reader = DiscImageReaderFactory.Resolve(cd.FilePath);
                        return reader.Read(cd.FilePath).TrackCount;
                    });

                    cd.TrackCount = trackCount;
                    break;
                case PbpFileItem pbp:
                    await Task.Run(() =>
                    {
                        using var stream = new FileStream(pbp.FilePath, FileMode.Open, FileAccess.Read);
                        var reader = new PbpReader(stream);
                        var meta = GameMetadataLookup.Find(reader.Discs[0].DiscID);

                        pbp.TitleName = meta?.ETitle ?? string.Empty;
                        pbp.TitleLocalName = meta?.LTitle ?? string.Empty;
                        pbp.Languages = meta?.Languages ?? [];
                        pbp.TitleId = string.Join(", ", reader.Discs.Select(d => d.DiscID));

                        if (PbpReader.TryGetResourceStream(ResourceType.ICON0, stream, out var iconStream))
                            pbp.Icon = iconStream?.ToBitmapImage();
                    });
                    break;
            }
        }
        catch { }
    }

    private async Task RunAsync()
    {
        _cts.Dispose();

        _cts = new CancellationTokenSource();

        ClearLog();

        _outputDir = ResolveCustomOutputDir();

        using (BeginWork())
        {
            try
            {
                int cnt = 0;

                AppendLog(Loc.S.LogJobsStartingIntegratedConvert(FileItems.Count), LogLevel.Highlight);

                foreach (var item in FileItems.ToList())
                {
                    _cts.Token.ThrowIfCancellationRequested();

                    var tracker = (IProgressTrackable)item;

                    if (tracker.State is ItemStatus.Done or ItemStatus.Unsupported)
                        continue;

                    tracker.State = ItemStatus.Waiting;
                    tracker.Progress = 0;
                    tracker.State = ItemStatus.Converting;

                    ScrollToItemRequested?.Invoke(item);

                    try
                    {
                        await ConvertOneAsync(item);
                        MainViewModel.SetTaskbarProgress(100);

                        tracker.Progress = 100;
                        tracker.State = ItemStatus.Done;
                        cnt++;
                    }
                    catch (CertsBinNotFoundException e)
                    {
                        AppendLog(e.Message, LogLevel.Error);
                        await SoundPlayer.PlayErrorAsync();
                        MainViewModel.SetTaskbarProgress(100, System.Windows.Shell.TaskbarItemProgressState.Error);
                        RunNavigateCerts?.Invoke(this, EventArgs.Empty);

                        tracker.State = ItemStatus.Failed;                        
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        AppendLog(Loc.S.LogItemConvertFailed(GetDisplayName(item), ex.Message), LogLevel.Error);
                        await SoundPlayer.PlayErrorAsync();
                        MainViewModel.SetTaskbarProgress(100, System.Windows.Shell.TaskbarItemProgressState.Error);

                        tracker.State = ItemStatus.Failed;
                        tracker.Progress = 0;                        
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

                foreach (var item in FileItems)
                {
                    var tracker = (IProgressTrackable)item;

                    if (tracker.State is ItemStatus.Waiting or ItemStatus.Converting)
                        tracker.State = ItemStatus.Cancelled;
                }
            }
            finally
            {
                CleanupTask();
            }
        }
    }

    private async Task ConvertOneAsync(object item)
    {
        var progress = new Progress<ProgressInfo>(p => 
        {
            ((IProgressTrackable)item).Progress = p.Percent;
            MainViewModel.SetTaskbarProgress(p.Percent);
        });

        void Log(string msg, LogLevel level, string? id = "") => AppendLog(msg, level);

        var switchConfig = AppConfig.Instance.Switch;

        switch (item)
        {
            case ConverterFileItem sw:
                {
                    switch (sw.Extension.ToLowerInvariant(), sw.SelectedTargetFormat.ToLowerInvariant())
                    {
                        case ("nsp", "xci"):
                            await NspXciConvertService.NspToXciAsync(sw.FilePath, _outputDir, progress, Log, _cts.Token);
                            break;
                        case ("nsp", "nsz"):
                            await NspCompressService.CompressAsync(sw.FilePath, _outputDir, switchConfig.CompressLevel, switchConfig.VerifyCompress, switchConfig.CompressionMode, progress, Log, _cts.Token);
                            break;
                        case ("nsp", "xcz"):
                            await NspXciConvertService.NspToXczAsync(sw.FilePath, _outputDir, switchConfig.CompressLevel, switchConfig.VerifyCompress, switchConfig.CompressionMode, progress, Log, _cts.Token);
                            break;
                        case ("xci", "zsp"):
                            await NspXciConvertService.XciToNspAsync(sw.FilePath, _outputDir, progress, Log, _cts.Token);
                            break;
                        case ("xci", "xcz"):
                            await XciCompressService.CompressAsync(sw.FilePath, _outputDir, switchConfig.CompressLevel, switchConfig.VerifyCompress, switchConfig.CompressionMode, progress, Log, _cts.Token);
                            break;
                        case ("xci", "nsz"):
                            await NspXciConvertService.XciToNszAsync(sw.FilePath, _outputDir, switchConfig.CompressLevel, switchConfig.VerifyCompress, switchConfig.CompressionMode, progress, Log, _cts.Token);
                            break;
                        case ("nsz", "nsp"):
                            await NspCompressService.DecompressAsync(sw.FilePath, _outputDir, progress, Log, _cts.Token);
                            break;
                        case ("nsz", "xci"):
                            await NspXciConvertService.NszToXciAsync(sw.FilePath, _outputDir, progress, Log, _cts.Token);
                            break;
                        case ("nsz", "xcz"):
                            await NspXciConvertService.NszToXczAsync(sw.FilePath, _outputDir, switchConfig.CompressLevel, switchConfig.VerifyCompress, switchConfig.CompressionMode, progress, Log, _cts.Token);
                            break;
                        case ("xcz", "xci"):
                            await XciCompressService.DecompressAsync(sw.FilePath, _outputDir, progress, Log, _cts.Token);
                            break;
                        case ("xcz", "nsp"):
                            await NspXciConvertService.XczToNspAsync(sw.FilePath, _outputDir, progress, Log, _cts.Token);
                            break;
                        case ("xcz", "nsz"):
                            await NspXciConvertService.XczToNszAsync(sw.FilePath, _outputDir, switchConfig.CompressLevel, switchConfig.VerifyCompress, switchConfig.CompressionMode, progress, Log, _cts.Token);
                            break;
                        default:
                            throw new NotSupportedException(Loc.S.ErrUnsupportedConversion(sw.Extension, sw.SelectedTargetFormat));
                    }
                }
                break;
            case Core.Models.N3DS.FileItem ds:
                {
                    KeyStore key = new();

                    switch (ds.Extension.ToLowerInvariant(), ds.SelectedTargetFormat.ToUpperInvariant())
                    {
                        case ("cci", "CIA") or ("3ds", "CIA"):
                            await new CciToCiaConverter(key).ConvertAsync(ds.FilePath, _outputDir, progress, AppendLog, _cts.Token);
                            break;
                        case ("cia", "CCI"):
                            await new CiaToCciConverter(key).ConvertAsync(ds.FilePath, _outputDir, progress, AppendLog, _cts.Token);
                            break;
                        case ("cci", "ZCCI") or ("3ds", "ZCCI"):
                            await Z3dsCompressor.CompressAsync(ds.FilePath, _outputDir, AppConfig.Instance.Azahar.CompressionMode, progress, AppendLog, _cts.Token);
                            break;
                        case ("cia", "ZCCI"):
                            await Z3dsCompressor.CompressFromCiaAsync(ds.FilePath, _outputDir, AppConfig.Instance.Azahar.CompressionMode, progress, AppendLog, _cts.Token);
                            break;
                        case ("zcci", "CCI"):
                            await Z3dsDecompressor.DecompressAsync(ds.FilePath, _outputDir, progress, AppendLog, _cts.Token);
                            break;
                        case ("zcci", "CIA"):
                            await new CciToCiaConverter(key).ConvertAsync(ds.FilePath, _outputDir, progress, AppendLog, _cts.Token);
                            break;
                        default:
                            throw new NotSupportedException(Loc.S.ErrUnsupportedConversion(ds.Extension, ds.SelectedTargetFormat));
                    }
                }
                break;
            case Core.Models.WiiU.FileItem wu:
                await Task.Run(() => ConvertWiiUOne(wu, _cts.Token));
                break;
            case ConvertFileItem cd:
                await ConvertCdOneAsync(cd, progress, _cts.Token);
                break;
            case DiscConvertFileItem disc:
                await ConvertDiscOneAsync(disc, progress, _cts.Token);
                break;
            case PbpFileItem pbp:
                {
                    var unpacker = new PbpUnpacker
                    {
                        OnNotify = msg => AppendLog(msg),
                        OnProgress = percent => ((IProgressTrackable)pbp).Progress = percent
                    };

                    await unpacker.UnpackAsync(pbp.FilePath, ResolveOutputDir(pbp.FilePath), true, _cts.Token);
                }
                break;
        }
    }

    private async Task ConvertCdOneAsync(ConvertFileItem cd, IProgress<ProgressInfo> progress, CancellationToken ct)
    {
        if (cd.SelectedTargetFormat != "CHD")
        {
            var reader = DiscImageReaderFactory.Resolve(cd.FilePath);
            var discImage = reader.Read(cd.FilePath);
            var outDir = ResolveOutputDir(cd.FilePath);

            if (cd.OutputFormat == Core.Models.CD.OutputFormat.Iso)
                await IsoWriter.WriteAsync(discImage, outDir, cd.FileName, progress, ct);
            else
                await BinCueWriter.WriteAsync(discImage, outDir, cd.FileName, progress, ct);

            return;
        }

        var ccdReader = DiscImageReaderFactory.Resolve(cd.FilePath);
        var ccdImage = ccdReader.Read(cd.FilePath);
        var tempCuePath = await BinCueWriter.WriteAsync(ccdImage, _outputDir ?? cd.Directory, cd.FileName, progress, ct);
        var tempBinPath = Path.ChangeExtension(tempCuePath, ".bin");

        try
        {
            FileConverter chdFromCcd = new(AppConfig.Instance.Chdman.Compression);

            chdFromCcd.LogMessage += (_, e) => AppendLog(e.Message, e.Level);

            var chdFromCcdResult = await chdFromCcd.ConvertFileAsync(tempCuePath, _outputDir, progress, null, ct);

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

    private async Task ConvertDiscOneAsync(DiscConvertFileItem item, IProgress<ProgressInfo> progress, CancellationToken ct)
    {
        string ext = item.Extension.ToLowerInvariant();
        string target = item.SelectedTargetFormat.ToUpperInvariant();

        if (item.DetectedFormat is RomFormat.Gcm or RomFormat.Wbfs or RomFormat.Gcz or RomFormat.Wia or RomFormat.Rvz or RomFormat.Wii)
        {
            var detected = FormatDetector.Detect(item.FilePath);
            DiscImageConverter wiiGCConverter = new();

            wiiGCConverter.LogMessage += (_, e) => AppendLog(e.Message, e.Level);
            wiiGCConverter.ProgressChanged += (_, e) => Application.Current.Dispatcher.Invoke(() => item.Progress = e.Progress);

            string outputExtension = detected.Format is RomFormat.Wbfs or RomFormat.Wii or RomFormat.Rvz && !string.IsNullOrEmpty(item.SelectedTargetFormat) ? item.SelectedTargetFormat.ToLowerInvariant() : detected.OutputExtension;

            await wiiGCConverter.ConvertFileAsync(item.FilePath, _outputDir, detected.Format.ToString(), outputExtension, AppConfig.Instance.WiiGC.CompressLevel, ct);

            return;
        }

        if (ext is "cso" or "zso")
        {
            string outPath = Utils.GetUniqueFilePath(Utils.ResolveOutputFilePath(item.FilePath, target.ToLowerInvariant(), _outputDir));

            CsoService csoService = new();

            try
            {
                switch (ext, target)
                {
                    case ("cso", "ISO") or ("zso", "ISO"):
                        await using (var input = File.OpenRead(item.FilePath))
                        await using (var output = File.Create(outPath))
                            await CsoService.DecompressAsync(input, output, progress, ct);
                        break;
                    case ("cso", "ZSO"):
                        await using (var input = File.OpenRead(item.FilePath))
                        await using (var output = File.Create(outPath))
                            await CsoService.TranscodeAsync(input, output, targetMagic: CsoHeader.MagicZSO, targetIsLz4: true, progress: progress, ct: ct);
                        break;
                    case ("zso", "CSO"):
                        await using (var input = File.OpenRead(item.FilePath))
                        await using (var output = File.Create(outPath))
                            await CsoService.TranscodeAsync(input, output, targetMagic: CsoHeader.MagicCSO, targetIsLz4: false, progress: progress, ct: ct);
                        break;
                    case ("cso", "CHD") or ("zso", "CHD"):
                        await csoService.CompressCsoToChdAsync(item.FilePath, outPath, progress, AppConfig.Instance.Chdman.Compression, ct);
                        break;
                    default:
                        throw new NotSupportedException(Loc.S.ErrUnsupportedConversion(ext, target));
                }
            }
            catch
            {
                if (File.Exists(outPath))
                {
                    try
                    {
                        File.Delete(outPath);
                    }
                    catch { }
                }

                throw;
            }

            return;
        }

        if (target is "CSO" or "ZSO")
        {
            string outPath = Utils.GetUniqueFilePath(Utils.ResolveOutputFilePath(item.FilePath, target.ToLowerInvariant(), _outputDir));

            try
            {
                if (ext == "chd")
                {
                    await using var output = File.Create(outPath);

                    if (target == "CSO")
                        await CsoService.CompressFromChdAsync(item.FilePath, output, version: 1, progress: progress, ct: ct);
                    else
                        await CsoService.CompressFromChdAsync(item.FilePath, output, magic: CsoHeader.MagicZSO, isLz4: true, progress: progress, ct: ct);
                }
                else
                {
                    await using var input = File.OpenRead(item.FilePath);
                    await using var output = File.Create(outPath);

                    if (target == "CSO")
                        await CsoService.CompressAsync(input, output, progress: progress, ct: ct);
                    else
                        await CsoService.CompressAsync(input, output, magic: CsoHeader.MagicZSO, isLz4: true, progress: progress, ct: ct);
                }
            }
            catch
            {
                if (File.Exists(outPath))
                {
                    try 
                    {
                        File.Delete(outPath);
                    } 
                    catch { }
                }

                throw;
            }

            return;
        }

        if (ext == "cue" && target == "ISO")
        {
            var cueImage = DiscImageReaderFactory.Resolve(item.FilePath).Read(item.FilePath);

            await CookedIsoWriter.WriteAsync(cueImage, ResolveOutputDir(item.FilePath), item.FileName, progress, ct);

            return;
        }

        FileConverter converter = new(AppConfig.Instance.Chdman.Compression);

        converter.LogMessage += (_, e) => AppendLog(e.Message, e.Level);

        var result = await converter.ConvertFileAsync(item.FilePath, _outputDir, progress, item.SelectedTargetFormat, ct);

        if (!result.Success)
            throw new InvalidOperationException(result.Message);
    }

    private void ConvertWiiUOne(Core.Models.WiiU.FileItem item, CancellationToken ct)
    {
        var sources = Converter.OpenSources(item.FilePath, KeysPath);
        var outputRoot = ResolveOutputDir(item.FilePath);

        try
        {
            int total = sources.Count;

            for (int i = 0; i < sources.Count; i++)
            {
                ct.ThrowIfCancellationRequested();

                var source = sources[i];
                var outputName = Converter.BuildOutputName(source, item.TitleName);

                void OnFileProgress(int done, int totalFiles, string label)
                {
                    int subPercent = totalFiles > 0 ? (int)(done * 100.0 / totalFiles) : 100;
                    item.Progress = (int)(((i * 100.0) + subPercent) / total);
                }

                switch (item.SelectedTargetFormat)
                {
                    case "WUP":
                        var wupFolder = Utils.GetUniqueFolderPath(Path.Combine(outputRoot, $"{outputName} [WUP]"));
                        Converter.ConvertToWup(source, wupFolder, OnFileProgress, ct);
                        break;
                    case "Loadiine":
                        var loadiineFolder = Utils.GetUniqueFolderPath(Path.Combine(outputRoot, $"{outputName} [Loadiine]"));
                        Converter.ConvertToLoadiine(source, loadiineFolder, OnFileProgress, ct);
                        break;
                    case "WUA":
                        var wuaFile = Utils.GetUniqueFilePath(Path.Combine(outputRoot, $"{outputName}.wua"));
                        Converter.ConvertToWua(source, wuaFile, OnFileProgress, ct);
                        break;
                    default:
                        throw new NotSupportedException(Loc.S.ErrUnsupportedOutputFormat(item.SelectedTargetFormat));
                }
            }
        }
        finally
        {
            foreach (var s in sources)
                s.Dispose();
        }
    }
    private string ResolveOutputDir(string sourcePath) => _outputDir ?? Path.GetDirectoryName(sourcePath)!;

    private static string GetDisplayName(object item) => item switch
    {
        FileItemBase f => f.FileName,
        _ => Loc.S.LabelUnknown
    };

    private static IEnumerable<string> ExpandPaths(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            if (Directory.Exists(path))
            {
                if (WupTitleSource.LooksLikeWupFolder(path) || LooksLikeLoadiineFolder(path))
                {
                    yield return path;
                    continue;
                }

                var opts = new EnumerationOptions
                {
                    IgnoreInaccessible = true,
                    RecurseSubdirectories = true,
                    AttributesToSkip = FileAttributes.System | FileAttributes.Hidden
                };

                foreach (var f in Directory.EnumerateFiles(path, "*.*", opts))
                    if (SupportedExtensions.Contains(Path.GetExtension(f)))
                        yield return f;
            }
            else if (File.Exists(path) && SupportedExtensions.Contains(Path.GetExtension(path)))
            {
                yield return path;
            }
        }
    }

    private static bool LooksLikeLoadiineFolder(string path) => Directory.Exists(Path.Combine(path, "code")) && Directory.Exists(Path.Combine(path, "content")) && Directory.Exists(Path.Combine(path, "meta"));
}