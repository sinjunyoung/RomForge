using Common.Models;
using Common.Localization;
using Common.Services;
using N3DS.Core.Crypto;
using RomForge.Core;
using RomForge.Core.Models.N3DS;
using RomForge.Core.Services;
using RomForge.Core.Services.N3DS;
using RomForge.Core.UI.Command;
using RomForge.Core.UI.Guide;
using System.IO;
using System.Windows;
using System.Windows.Input;

namespace RomForge.ViewModels.N3DS;

public class RepackMainViewModel : ProgressToolTabViewModel
{
    private CancellationTokenSource _patchCts = new();
    private BuildMode? _currentMode;
    private bool _patchLoading;
    private int _romVersion;
    private int _patchVersion;
    private readonly RepackService _service;
    private PatchSet? _patch;

    public RepackOutputFormat OutputFormat { get; set { SetProperty(ref field, value); OnPropertyChanged(nameof(IsCciFormat)); OnPropertyChanged(nameof(IsZcciFormat)); OnPropertyChanged(nameof(IsCiaFormat)); } } = RepackOutputFormat.Cci;

    public bool IsCciFormat
    {
        get => OutputFormat == RepackOutputFormat.Cci;
        set
        {
            if (value)
                OutputFormat = RepackOutputFormat.Cci;
        }
    }

    public bool IsZcciFormat
    {
        get => OutputFormat == RepackOutputFormat.Zcci;
        set
        {
            if (value)
                OutputFormat = RepackOutputFormat.Zcci;
        }
    }

    public bool IsCiaFormat
    {
        get => OutputFormat == RepackOutputFormat.Cia;
        set
        {
            if (value)
                OutputFormat = RepackOutputFormat.Cia;
        }
    }

    public string InputPath { get; set { SetProperty(ref field, value); OnPropertyChanged(nameof(InputHintVisibility)); _ = RefreshRomInfoAsync(); } } = string.Empty;

    public string PatchPath { get; set { SetProperty(ref field, value); OnPropertyChanged(nameof(PatchHintVisibility)); _ = RefreshPatchAsync(); } } = string.Empty;

    public string OutputPath
    {
        get;
        set
        {
            SetProperty(ref field, value);
            OnPropertyChanged(nameof(OutputHintVisibility));

            AppConfig.Instance.OutputFolders.ThreeDsRepackOutputPath = value;

            if (string.IsNullOrEmpty(InputPath))
                _ = RefreshRomInfoAsync();
        }
    } = string.Empty;

    public TitleViewModel? RomInfo { get; set { SetProperty(ref field, value); OnPropertyChanged(nameof(RomInfoVisibility)); } }

    public PatchDisplay? PatchInfo { get; private set { SetProperty(ref field, value); OnPropertyChanged(nameof(PatchInfoVisibility)); } }

    public Visibility InputHintVisibility => string.IsNullOrEmpty(InputPath) ? Visibility.Visible : Visibility.Collapsed;

    public Visibility PatchHintVisibility => string.IsNullOrEmpty(PatchPath) ? Visibility.Visible : Visibility.Collapsed;

    public Visibility OutputHintVisibility => string.IsNullOrEmpty(OutputPath) ? Visibility.Visible : Visibility.Collapsed;

    public Visibility RomInfoVisibility => RomInfo != null ? Visibility.Visible : Visibility.Collapsed;

    public Visibility PatchInfoVisibility => PatchInfo != null ? Visibility.Visible : Visibility.Collapsed;

    public bool IsUnpackRunning => IsLocked && _currentMode == BuildMode.UnpackOnly;

    public bool IsRebuildRunning => IsLocked && _currentMode == BuildMode.RebuildOnly;

    public bool IsFullRunning => IsLocked && (_currentMode == BuildMode.FullProcess || _patchLoading);

    public bool UnpackEnabled => !IsLocked || _currentMode == BuildMode.UnpackOnly;

    public bool RebuildEnabled => !IsLocked || _currentMode == BuildMode.RebuildOnly;

    public bool StartEnabled => !IsLocked || _currentMode == BuildMode.FullProcess || _patchLoading;

    public ICommand BrowseInputCommand { get; }
    public ICommand BrowsePatchFolderCommand { get; }
    public ICommand BrowsePatchFileCommand { get; }
    public ICommand BrowseOutputCommand { get; }

    public RepackMainViewModel()
    {
        _service = new RepackService(AppendLog, () => PatchPath);
        OutputPath = string.IsNullOrWhiteSpace(AppConfig.Instance.OutputFolders.ThreeDsRepackOutputPath) ? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "output") : AppConfig.Instance.OutputFolders.ThreeDsRepackOutputPath;
        BrowseInputCommand = new RelayCommand(async _ => await BrowseInput());
        BrowsePatchFolderCommand = new RelayCommand(_ => BrowsePatchFolder());
        BrowsePatchFileCommand = new RelayCommand(_ => BrowsePatchFile());
        BrowseOutputCommand = new RelayCommand(async _ => await BrowseOutput());

        _ = RefreshRomInfoAsync();

        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(IsLocked))
                NotifyButtonStates();
        };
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

        NotifyButtonStates();

        using (BeginWork())
        {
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
                NotifyButtonStates();
            }
        }
    }

    public override void Cancel()
    {
        base.Cancel();
        _patchCts.Cancel();
    }

    public override string? HelpPageKey => "3ds-merge";

    public override IReadOnlyList<GuideStep>? BuildGuide() =>
    [
        new GuideStep("N3DS.Repack.Source", () => Loc.S.Guide3dsRepackSource),
        new GuideStep("N3DS.Repack.Patch", () => Loc.S.Guide3dsRepackPatch),
        new GuideStep("N3DS.Repack.Info", () => Loc.S.Guide3dsRepackInfo, null, null, ShowGuideDemo, HideGuideDemo),
        new GuideStep("N3DS.Repack.Format", () => Loc.S.Guide3dsRepackFormat),
        new GuideStep("N3DS.Repack.Output", () => Loc.S.Guide3dsRepackOutput),
        new GuideStep("N3DS.Repack.Unpack", () => Loc.S.Guide3dsRepackUnpack),
        new GuideStep("N3DS.Repack.Rebuild", () => Loc.S.Guide3dsRepackRebuild),
        new GuideStep("N3DS.Repack.Start", () => Loc.S.Guide3dsRepackStart)
    ];

    public bool IsGuideDemoGameVisible { get; private set { SetProperty(ref field, value); OnPropertyChanged(nameof(GuideDemoGameVisibility)); } }

    public PatchDisplay? GuideDemoPatch { get; private set { SetProperty(ref field, value); OnPropertyChanged(nameof(GuideDemoPatchVisibility)); } }

    public Visibility GuideDemoGameVisibility => IsGuideDemoGameVisible ? Visibility.Visible : Visibility.Collapsed;

    public Visibility GuideDemoPatchVisibility => GuideDemoPatch != null ? Visibility.Visible : Visibility.Collapsed;

    private void ShowGuideDemo()
    {
        IsGuideDemoGameVisible = RomInfo == null;
        GuideDemoPatch = PatchInfo == null ? new PatchDisplay("ZIP", "sample_patch.zip", Loc.S.LabelTargetTitleId("000400000012A000"), Loc.S.LabelFileCountN("12"), Loc.S.MsgPatchRomMatches, false) : null;
    }

    private void HideGuideDemo()
    {
        IsGuideDemoGameVisible = false;
        GuideDemoPatch = null;
    }

    private async Task ExecuteAsync(BuildMode mode, CancellationToken ct)
    {
        var keyStore = KeyStoreProvider.Instance.KeyStore;
        string unpackedPath = Path.Combine(OutputPath, "unpacked");

        if (mode == BuildMode.UnpackOnly && Directory.Exists(unpackedPath))
        {
            if (!MessageBoxHelper.ShowQuestion(Loc.S.MsgConfirmDiscardUnpacked))
                return;
            else
                Directory.Delete(unpackedPath, true);
        }

        var sw = System.Diagnostics.Stopwatch.StartNew();
        var progress = BuildProgressReporter();
        string inputFileName = Path.GetFileNameWithoutExtension(InputPath);
        var reporter = new ProgressReporter(inputFileName, string.Empty, 0, progress);
        bool isCompleted = false;
        string? producedPath = null;
        var tempOutputs = new List<string>();
        var tempOutputsLock = new object();

        void TrackOutput(string path)
        {
            lock (tempOutputsLock)
                tempOutputs.Add(path);
        }

        try
        {
            Directory.CreateDirectory(OutputPath);

            switch (mode)
            {
                case BuildMode.UnpackOnly:
                    await Task.Run(() => _service.UnpackAsync(InputPath, unpackedPath, keyStore, reporter.CreateAction(), ct), ct);
                    break;
                case BuildMode.RebuildOnly:
                    producedPath = await Task.Run(() => _service.RepackAsync(unpackedPath, OutputPath, RomInfo?.ShortDescription, RomInfo?.ShortDescriptionChanged == true ? RomInfo.ShortDescription : null, RomInfo?.PublisherChanged == true ? RomInfo.Publisher : null, keyStore, OutputFormat, reporter.CreateAction(), progress, TrackOutput, ct), ct); break;
                case BuildMode.FullProcess:
                    string safeName = Utils.SafeFileName(RomInfo?.ShortDescription ?? string.Empty);
                    string fileName = string.IsNullOrEmpty(safeName) ? inputFileName : safeName;
                    string? titleId = RomInfo?.TitleId;
                    string namePart = string.IsNullOrEmpty(titleId) ? fileName : $"{fileName} [{titleId}]";
                    string outputBasePath = Path.Combine(OutputPath, namePart + "_Repack");

                    producedPath = await Task.Run(() => _service.RepackDirectAsync(InputPath, outputBasePath, keyStore, RomInfo?.ShortDescriptionChanged == true ? RomInfo.ShortDescription : null, RomInfo?.PublisherChanged == true ? RomInfo.Publisher : null, OutputFormat, reporter.CreateAction(), progress, TrackOutput, ct), ct); break;
            }

            isCompleted = true;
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
            if (!isCompleted)
            {
                if (mode != BuildMode.UnpackOnly)
                {
                    var toDelete = tempOutputs.Concat(producedPath != null ? [producedPath] : []).Distinct();

                    foreach (string path in toDelete)
                    {
                        if (File.Exists(path))
                            try 
                            { 
                                File.Delete(path); 
                            } 
                            catch { }
                    }
                }

                if (mode == BuildMode.UnpackOnly && Directory.Exists(unpackedPath))
                    try 
                    { 
                        Directory.Delete(unpackedPath, true); 
                    }
                    catch { }
            }
        }
    }

    private async Task RefreshRomInfoAsync()
    {
        int version = ++_romVersion;
        TitleViewModel? info;

        if (!string.IsNullOrEmpty(InputPath) && File.Exists(InputPath))
            info = await RomInfoParser.ParseFromFileAsync(InputPath);
        else
            info = await RomInfoParser.ParseFromUnpackedAsync(OutputPath);

        if (version != _romVersion)
            return;

        RomInfo = info;

        RebuildPatchDisplay();
    }

    private async Task RefreshPatchAsync()
    {
        int version = ++_patchVersion;

        _patchCts.Cancel();

        _patch = null;
        PatchInfo = null;

        string path = PatchPath.Trim();

        if (path.Length == 0)
            return;

        _patchCts = new CancellationTokenSource();

        var ct = _patchCts.Token;

        _patchLoading = true;

        using (BeginWork())
        {
            try
            {
                ProgressLabel = Loc.S.ProgressAnalyzingPatchInfo;

                var patch = await Task.Run(() => PatchParser.Parse(path, ct), ct);

                if (version != _patchVersion)
                    return;

                _patch = patch;

                RebuildPatchDisplay();
                AppendLog(Loc.S.LogPatchInfoRead(patch.FileCount), LogLevel.Info);
            }
            catch (OperationCanceledException)
            {
                if (version == _patchVersion)
                {
                    PatchInfo = PatchDisplay.Failed(Loc.S.MsgCancelled);

                    AppendLog(Loc.S.LogPatchReadCancelled, LogLevel.Error);
                }
            }
            catch (Exception ex)
            {
                if (version == _patchVersion)
                {
                    PatchInfo = PatchDisplay.Failed(ex.Message);
                    MainViewModel.SetTaskbarProgress(100, System.Windows.Shell.TaskbarItemProgressState.Error);
                    AppendLog(Loc.S.LogPatchReadFailed(ex.Message), LogLevel.Error);
                }
            }
            finally
            {
                _patchLoading = false;

                CleanupTask();
                NotifyButtonStates();
            }
        }
    }

    private void RebuildPatchDisplay()
    {
        if (_patch == null)
            return;

        string? titleId = RomInfo?.TitleId;
        string? productCode = RomInfo?.ProductCode;

        PatchInfo = PatchDisplay.From(_patch, titleId, productCode);
    }

    private bool Validate(BuildMode mode, out string error)
    {
        error = string.Empty;

        if (mode != BuildMode.RebuildOnly && string.IsNullOrEmpty(InputPath))
        {
            error = Loc.S.ErrSelectSourceFile;
            return false;
        }

        if (string.IsNullOrEmpty(OutputPath))
        {
            error = Loc.S.ErrSelectWorkFolder;
            return false;
        }

        if (mode == BuildMode.RebuildOnly)
        {
            string unpackedPath = Path.Combine(OutputPath, "unpacked");

            if (!Directory.Exists(unpackedPath))
            {
                error = Loc.S.ErrNoUnpackedData;
                return false;
            }
        }

        if (!string.IsNullOrWhiteSpace(PatchPath))
        {
            if (_patch == null)
            {
                error = Loc.S.ErrPatchInfoUnreadable;
                return false;
            }

            string? titleId = RomInfo?.TitleId;
            string? productCode = RomInfo?.ProductCode;

            if ((titleId != null || productCode != null) && !_patch.MatchesRom(titleId, productCode))
            {
                error = Loc.S.ErrPatchTargetMismatch(titleId ?? productCode);
                return false;
            }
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

    private async Task BrowseInput()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = Loc.S.DialogSelectSourceFile,
            Filter = $"{Loc.S.FilterRomFiles3ds}|*.cci;*.zcci;*.3ds;*.cia;*.bcci;*.bcia"
        };

        if (dlg.ShowDialog() == true)
            InputPath = dlg.FileName;
    }

    private void BrowsePatchFolder()
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = Loc.S.DialogSelectKoreanPatchFolder };

        if (dlg.ShowDialog() == true)
            PatchPath = dlg.FolderName;
    }

    private void BrowsePatchFile()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = Loc.S.DialogSelectKoreanPatch,
            Filter = $"{Loc.S.FilterKoreanPatchArchive}|*.zip;*.7z"
        };

        if (dlg.ShowDialog() == true)
            PatchPath = dlg.FileName;
    }

    private async Task BrowseOutput()
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = Loc.S.DialogSelectWorkFolder };

        if (dlg.ShowDialog() == true)
            OutputPath = dlg.FolderName;
    }
}