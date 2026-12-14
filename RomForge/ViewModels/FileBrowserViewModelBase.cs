using Common.Localization;
using Common.Models;
using Common.Services;
using Microsoft.Win32;
using RomForge.Core.Models.Browser;
using RomForge.Core.Services;
using RomForge.Core.Services.Browser;
using RomForge.Core.UI.Command;
using RomForge.Core.ViewModels.Browser;
using RomForge.Views;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Input;

namespace RomForge.ViewModels;

public abstract class FileBrowserViewModelBase : ProgressToolTabViewModel
{
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase) { ".png", ".gif", ".jpg", ".jpeg", ".bmp", ".ico", ".tif", ".tiff" };

    private readonly BrowserCheckSet _checks = new();
    private readonly BrowserHistory _history = new();
    private readonly BrowserTreeController _tree;

    private IBrowserSession? _session;
    private BrowserFileIndex? _index;
    private bool _bulk;
    private bool _suppressSearch;

    public ObservableCollection<BrowserItemViewModel> Items { get; } = [];

    public ObservableCollection<BrowserTreeNode> TreeRoots => _tree.Roots;

    public string? SourcePath { get; private set { SetProperty(ref field, value); OnPropertyChanged(nameof(EntriesHintVisibility)); } }

    public string SearchText
    {
        get;
        set
        {
            if (!SetProperty(ref field, value))
                return;

            OnPropertyChanged(nameof(SearchHintVisibility));

            if (!_suppressSearch)
                RebuildItems();
        }
    } = string.Empty;

    public Visibility SearchHintVisibility => string.IsNullOrEmpty(SearchText) ? Visibility.Visible : Visibility.Collapsed;

    public string CurrentFolder { get; private set { SetProperty(ref field, value); OnPropertyChanged(nameof(DisplayPath)); } } = string.Empty;

    public string DisplayPath => "/" + CurrentFolder;

    public int CheckedCount { get; private set { SetProperty(ref field, value); OnPropertyChanged(nameof(CheckedText)); OnPropertyChanged(nameof(HasChecked)); } }

    public bool HasChecked => CheckedCount > 0;

    public bool AreCurrentChecked => Items.Count > 0 && Items.All(i => i.IsChecked);

    public string CheckedText => CheckedCount == 0 ? string.Empty : Loc.S.LabelFileBrowserChecked(CheckedCount);

    public Visibility EntriesHintVisibility => SourcePath is null ? Visibility.Visible : Visibility.Collapsed;

    public ICommand AddCommand { get; }

    public ICommand ClearCommand { get; }

    public ICommand UncheckAllCommand { get; }

    public ICommand BackCommand { get; }

    public ICommand ForwardCommand { get; }

    public ICommand UpCommand { get; }

    public ICommand SaveCheckedCommand { get; }

    public ICommand SaveAllCommand { get; }

    protected IBrowserSession? Session => _session;

    protected abstract string FormatName { get; }

    protected abstract string OpenFileFilter { get; }

    protected virtual bool DecryptOnSave => true;

    protected virtual bool AllowMultiple => false;

    protected FileBrowserViewModelBase()
    {
        _tree = new BrowserTreeController(NavigateTo);
        AddCommand = new RelayCommand(async _ => await AddAsync());
        ClearCommand = new RelayCommand(_ => Clear(), _ => SourcePath is not null);
        UncheckAllCommand = new RelayCommand(_ => UncheckAll(), _ => HasChecked);
        BackCommand = new RelayCommand(_ => GoBack(), _ => _history.CanGoBack);
        ForwardCommand = new RelayCommand(_ => GoForward(), _ => _history.CanGoForward);
        UpCommand = new RelayCommand(_ => GoUp(), _ => CurrentFolder.Length > 0);
        SaveCheckedCommand = new RelayCommand(async _ => await SaveCheckedAsync(), _ => HasChecked);
        SaveAllCommand = new RelayCommand(async _ => await SaveAllAsync(), _ => SourcePath is not null);
        CancelCommand = new RelayCommand(_ => Cancel());
    }

    protected abstract bool IsSupported(string path);

    protected abstract Task<IBrowserSession> OpenSessionAsync(string path);

    protected virtual Task<IBrowserSession> OpenSessionAsync(IReadOnlyList<string> paths) => OpenSessionAsync(paths[0]);

    protected virtual Task OnSessionOpenedAsync(string path, IBrowserSession session) => Task.CompletedTask;

    protected virtual string? PrepareSave(IBrowserSession session, IReadOnlyList<BrowserFile> files, bool decrypted) => null;

    public async Task OpenDroppedAsync(string[] files)
    {
        if (!AllowMultiple && files.Length != 1)
        {
            AppendLog(Loc.S.ErrFileBrowserSingleFileOnly, LogLevel.Error);
            return;
        }

        await OpenSourceAsync(files);
    }
    
    protected virtual BrowserViewKind GetViewKind(BrowserFile file) => ImageExtensions.Contains(Path.GetExtension(file.Path)) ? BrowserViewKind.Image : BrowserViewKind.Hex;
    
    public async Task OpenItemAsync(BrowserItemViewModel item)
    {
        if (!item.IsDirectory)
        {
            await ViewFileAsync(item.File!);
            return;
        }

        ClearSearch();
        NavigateTo(item.FullPath);
    }

    public void GoBack()
    {
        if (_history.CanGoBack)
            Navigate(_history.GoBack(CurrentFolder));
    }

    public void GoForward()
    {
        if (_history.CanGoForward)
            Navigate(_history.GoForward(CurrentFolder));
    }

    public void GoUp()
    {
        if (CurrentFolder.Length == 0)
            return;

        int slash = CurrentFolder.LastIndexOf('/');

        NavigateTo(slash < 0 ? string.Empty : CurrentFolder[..slash]);
    }

    public void SetCurrentChecked(bool value)
    {
        _bulk = true;

        foreach (var item in Items.ToList())
        {
            if (item.IsCheckEnabled)
                item.IsChecked = value;
        }

        _bulk = false;

        RefreshChecked();
    }

    public async Task SaveCheckedAsync()
    {
        if (_session is null || IsLocked || _checks.ExplicitCount == 0)
            return;

        var files = _checks.Filter(_session.Files);
        string? only = _checks.SingleExplicitPath;
        bool single = only is not null && files.Count == 1 && !_tree.Contains(only);

        await SaveFilesAsync(files, string.Empty, single);
    }

    public async Task SaveItemAsync(BrowserItemViewModel item)
    {
        if (_session is null || _index is null || IsLocked)
            return;

        string basePrefix = CurrentFolder.Length == 0 ? string.Empty : CurrentFolder + "/";
        List<BrowserFile> files = item.IsDirectory ? [.. _index.FilesUnder(item.FullPath)] : [item.File!];

        await SaveFilesAsync(files, basePrefix, !item.IsDirectory);
    }

    public async Task SaveAllAsync()
    {
        if (_session is null || IsLocked)
            return;

        await SaveFilesAsync([.. _session.Files], string.Empty, false);
    }

    private async Task AddAsync()
    {
        var dialog = new OpenFileDialog { Filter = OpenFileFilter, Multiselect = AllowMultiple };

        if (dialog.ShowDialog() == true)
            await OpenSourceAsync(dialog.FileNames);
    }

    private async Task OpenSourceAsync(string[] paths)
    {
        if (IsLocked || paths.Length == 0)
            return;

        if (!paths.All(IsSupported))
        {
            AppendLog(Loc.S.ErrNotFormatFile(FormatName), LogLevel.Error);
            return;
        }

        using (BeginWork())
        {
            try
            {
                var session = await OpenSessionAsync(paths);

                _session?.Dispose();
                _session = session;
                _index = new BrowserFileIndex(session.Files);
                SourcePath = paths[0];

                _checks.Clear();
                _history.Clear();
                ClearSearch();
                _tree.Build(_index, session.RootName);
                Navigate(string.Empty);
                RefreshChecked();
                await OnSessionOpenedAsync(paths[0], session);
                AppendLog(Loc.S.LogFileBrowserOpened(string.Join(", ", paths.Select(Path.GetFileName)), session.Files.Count), LogLevel.Ok);
            }
            catch (Exception ex)
            {
                AppendLog(Loc.S.LogError(ex.Message), LogLevel.Error);
                await SoundPlayer.PlayErrorAsync();
            }
        }
    }

    private void Clear()
    {
        _session?.Dispose();

        _session = null;
        _index = null;
        SourcePath = null;

        _checks.Clear();
        _history.Clear();
        _tree.Clear();
        Items.Clear();

        ClearSearch();

        CurrentFolder = string.Empty;
        CheckedCount = 0;

        CommandManager.InvalidateRequerySuggested();
    }

    private void ClearSearch()
    {
        if (SearchText.Length == 0)
            return;

        _suppressSearch = true;
        SearchText = string.Empty;
        _suppressSearch = false;
    }

    private void NavigateTo(string folder)
    {
        if (_session is null || string.Equals(folder, CurrentFolder, StringComparison.OrdinalIgnoreCase))
            return;

        _history.Visit(CurrentFolder);
        Navigate(folder);
    }

    private void Navigate(string folder)
    {
        CurrentFolder = folder;

        RebuildItems();
        _tree.Sync(folder);
        CommandManager.InvalidateRequerySuggested();
    }

    private void RebuildItems()
    {
        Items.Clear();

        if (_index is null)
            return;

        foreach (var entry in _index.List(CurrentFolder, SearchText.Trim()))
        {
            var item = BrowserItemViewModel.From(entry, OnItemChecked);

            ApplyCheckState(item);
            Items.Add(item);
        }

        OnPropertyChanged(nameof(AreCurrentChecked));
    }

    private void UncheckAll()
    {
        _checks.Clear();
        RefreshChecked();
    }

    private void ApplyCheckState(BrowserItemViewModel item) => item.SetCheckState(_checks.IsChecked(item.FullPath), !_checks.IsAncestorChecked(item.FullPath));

    private void OnItemChecked(BrowserItemViewModel item, bool value)
    {
        _checks.Set(item.FullPath, item.IsDirectory, value);

        if (!_bulk)
            RefreshChecked();
    }

    private void RefreshChecked()
    {
        foreach (var item in Items)
            ApplyCheckState(item);

        CheckedCount = _session is null ? 0 : _checks.CountFiles(_session.Files);

        OnPropertyChanged(nameof(AreCurrentChecked));
    }

    private async Task SaveFilesAsync(List<BrowserFile> files, string basePrefix, bool single)
    {
        if (files.Count == 0)
            return;

        if (single)
        {
            var dialog = new SaveFileDialog { FileName = Path.GetFileName(files[0].Path) };

            if (dialog.ShowDialog() != true)
                return;

            await SaveAsync([(files[0], dialog.FileName)], Path.GetDirectoryName(dialog.FileName)!);

            return;
        }

        string? folder = BrowseFolder();

        if (folder is null)
            return;

        List<(BrowserFile File, string Destination)> jobs;

        try
        {
            jobs = BrowserFileSaver.PlanFolder(files, basePrefix, folder);
        }
        catch (InvalidDataException ex)
        {
            AppendLog(ex.Message, LogLevel.Error);
            await SoundPlayer.PlayErrorAsync();
            return;
        }

        await SaveAsync(jobs, folder);
    }

    private static string? BrowseFolder()
    {
        var dialog = new Ookii.Dialogs.Wpf.VistaFolderBrowserDialog
        {
            Description = Loc.S.ToolTipBrowseOutput,
            UseDescriptionForTitle = true
        };

        return dialog.ShowDialog() == true ? dialog.SelectedPath : null;
    }

    private async Task SaveAsync(List<(BrowserFile File, string Destination)> jobs, string openFolderPath)
    {
        var session = _session!;
        bool decrypted = DecryptOnSave;
        string? blocker = PrepareSave(session, [.. jobs.Select(j => j.File)], decrypted);

        if (blocker is not null)
        {
            AppendLog(blocker, LogLevel.Error);
            await SoundPlayer.PlayErrorAsync();
            return;
        }

        bool done = await RunJobAsync((progress, ct) => Task.Run(() => BrowserFileSaver.Write(session, jobs, decrypted, progress, ct), ct));

        if (!done)
            return;

        AppendLog(Loc.S.LogFileBrowserSaved(jobs.Count, openFolderPath), LogLevel.Ok);
        await SoundPlayer.PlayCompleteAsync();
        openFolderPath.OpenFolder();
    }

    private async Task ViewFileAsync(BrowserFile file)
    {
        if (_session is null || IsLocked)
            return;

        var session = _session;
        bool decrypted = DecryptOnSave;
        string? blocker = PrepareSave(session, [file], decrypted);

        if (blocker is not null)
        {
            AppendLog(blocker, LogLevel.Error);
            await SoundPlayer.PlayErrorAsync();
            return;
        }

        string tempPath = Path.Combine(Path.GetTempPath(), $"RomForge_{Guid.NewGuid():N}.tmp");

        try
        {
            bool done = await RunJobAsync((progress, ct) => Task.Run(() => BrowserFileSaver.Write(session, [(file, tempPath)], decrypted, progress, ct), ct));

            if (done)
                BrowserFileViewer.Show(Application.Current.MainWindow, Path.GetFileName(file.Path), tempPath, GetViewKind(file));
        }
        finally
        {
            TryDeleteTemp(tempPath);
        }
    }

    private async Task<bool> RunJobAsync(Func<IProgress<ProgressInfo>, CancellationToken, Task> job)
    {
        using (BeginWork())
        {
            CancellationTokenSource = new CancellationTokenSource();

            try
            {
                await job(BuildProgressReporter(), CancellationTokenSource.Token);
                return true;
            }
            catch (OperationCanceledException)
            {
                AppendLog(Loc.S.LogJobCancelled, LogLevel.Error);
                await SoundPlayer.PlayCancelAsync();
                MainViewModel.SetTaskbarProgress(0);

                return false;
            }
            catch (Exception ex)
            {
                AppendLog(Loc.S.LogError(ex.Message), LogLevel.Error);
                await SoundPlayer.PlayErrorAsync();
                MainViewModel.SetTaskbarProgress(100, System.Windows.Shell.TaskbarItemProgressState.Error);

                return false;
            }
            finally
            {
                CancellationTokenSource?.Dispose();

                CancellationTokenSource = null;

                CleanupTask();
            }
        }
    }

    private static void TryDeleteTemp(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch { }
    }
}