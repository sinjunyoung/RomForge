using Common.Localization;
using Common.Models;
using Common.Services;
using RomForge.Core;
using RomForge.Core.Models.PS3;
using RomForge.Core.Models.PSVita;
using RomForge.Core.Services;
using RomForge.Core.Services.PS3;
using RomForge.Core.Services.PSVita;
using RomForge.Core.UI.Command;
using RomForge.Core.UI.Guide;
using RomForge.Core.ViewModels.PS3;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;

namespace RomForge.ViewModels.PS3;

public class DownloadMainViewModel : ProgressToolTabViewModel
{
    private readonly Stopwatch _totalSw = new();
    private readonly HashSet<Ps3CatalogItem> _checkedItems = [];
    private List<Ps3CatalogGroup> _searchResults = [];
    private int _resultCount;

    public ObservableCollection<Ps3RowViewModel> Rows { get; private set { SetProperty(ref field, value); } } = [];

    public IReadOnlyList<NpsRegionOption> RegionOptions { get; private set { SetProperty(ref field, value); } } = [new NpsRegionOption(null)];

    public NpsRegionOption? SelectedRegion
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
                Search();
        }
    }

    public string? SearchTitleId { get; set { SetProperty(ref field, value); } }

    public string? SearchName { get; set { SetProperty(ref field, value); } }

    public bool? AllChecked
    {
        get
        {
            if (Rows.Count == 0)
                return false;

            int checkedCount = Rows.Count(r => r.IsChecked);

            return checkedCount == 0 ? false : checkedCount == Rows.Count ? true : null;
        }
    }

    public string ResultText => Loc.S.LabelNpsResultSelected(_resultCount, _checkedItems.Count);

    public string? OutputPath
    {
        get;
        set
        {
            SetProperty(ref field, value);

            AppConfig.Instance.OutputFolders.Ps3DownloadOutputPath = value;

            OnPropertyChanged(nameof(OutputHintVisibility));
        }
    }

    public Visibility OutputHintVisibility => string.IsNullOrWhiteSpace(OutputPath) ? Visibility.Visible : Visibility.Collapsed;

    public bool ShowCheckedOnly
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
                RebuildRows();
        }
    }

    public bool CanShowCheckedOnly => ShowCheckedOnly || _checkedItems.Count > 0;

    public override IReadOnlyList<GuideStep>? BuildGuide() =>
    [
        new GuideStep("PS3.Download.Search", () => Loc.S.GuidePs3DownloadSearch),
        new GuideStep("PS3.Download.List", () => Loc.S.GuidePs3DownloadList),
        new GuideStep("PS3.Download.Buttons", () => Loc.S.GuidePs3DownloadButtons),
        new GuideStep("PS3.Download.Path", () => Loc.S.GuidePs3DownloadPath),
        new GuideStep("PS3.Download.Start", () => Loc.S.GuidePs3DownloadStart)
    ];

    public ICommand SearchCommand { get; }

    public ICommand ClearCheckedCommand { get; }

    public ICommand ToggleAllCheckedCommand { get; }

    public ICommand BrowseOutputCommand { get; }

    public DownloadMainViewModel()
    {
        OutputPath = OutputFolderDefaults.Resolve(AppConfig.Instance.OutputFolders.Ps3DownloadOutputPath);

        SearchCommand = new RelayCommand(_ => Search(), _ => Ps3CatalogService.Instance.IsLoaded);
        ClearCheckedCommand = new RelayCommand(_ => ClearChecked(), _ => _checkedItems.Count > 0);
        ToggleAllCheckedCommand = new RelayCommand(_ => ToggleAllChecked(), _ => Rows.Count > 0);
        BrowseOutputCommand = new RelayCommand(_ => BrowseOutput());
        CancelCommand = new RelayCommand(_ => Cancel());

        _ = LoadCatalogAsync();
    }

    private async Task LoadCatalogAsync()
    {
        try
        {
            await Ps3CatalogService.Instance.LoadAsync();

            RegionOptions = [new NpsRegionOption(null), .. Ps3CatalogService.Instance.Regions.Select(r => new NpsRegionOption(r))];
            SelectedRegion = RegionOptions[0];

            CommandManager.InvalidateRequerySuggested();
        }
        catch (Exception ex)
        {
            AppendLog(Loc.S.LogError(ex.Message), LogLevel.Error);
        }
    }

    private void Search()
    {
        if (!Ps3CatalogService.Instance.IsLoaded)
            return;

        _searchResults = Ps3CatalogService.Instance.Search(SearchTitleId, SelectedRegion?.Value, SearchName);
        _resultCount = _searchResults.Count;

        if (ShowCheckedOnly)
            ShowCheckedOnly = false;
        else
            RebuildRows();
    }

    private void RebuildRows()
    {
        Rows = ShowCheckedOnly ? [.. BuildCheckedRows()] : [.. _searchResults.Select(g => CreateRow(g.Item, g, isChild: false))];

        NotifyCheckedChanged();
    }

    private IEnumerable<Ps3RowViewModel> BuildCheckedRows() => _checkedItems
        .OrderBy(i => i.TitleId, StringComparer.OrdinalIgnoreCase)
        .ThenBy(i => i.Kind)
        .Select(i => CreateRow(i, null, isChild: i.Kind != NpsEntryKind.Game));

    private void NotifyCheckedChanged()
    {
        OnPropertyChanged(nameof(ResultText));
        OnPropertyChanged(nameof(AllChecked));
        OnPropertyChanged(nameof(CanShowCheckedOnly));

        CommandManager.InvalidateRequerySuggested();
    }

    private Ps3RowViewModel CreateRow(Ps3CatalogItem item, Ps3CatalogGroup? group, bool isChild) => new(item, group, isChild, _checkedItems.Contains, SetChecked);

    private void SetChecked(Ps3CatalogItem item, bool isChecked)
    {
        if (isChecked)
            _checkedItems.Add(item);
        else
            _checkedItems.Remove(item);

        NotifyCheckedChanged();
    }

    private void ToggleAllChecked()
    {
        bool target = AllChecked != true;

        foreach (var row in Rows)
        {
            if (target)
                _checkedItems.Add(row.Item);
            else
                _checkedItems.Remove(row.Item);

            row.RefreshChecked();
        }

        NotifyCheckedChanged();
    }

    private void ClearChecked()
    {
        _checkedItems.Clear();

        if (ShowCheckedOnly)
        {
            ShowCheckedOnly = false;
            return;
        }

        foreach (var row in Rows)
            row.RefreshChecked();

        NotifyCheckedChanged();
    }

    public bool SortRows(string column, ListSortDirection direction)
    {
        if (Rows.Count == 0)
            return false;

        int sign = direction == ListSortDirection.Ascending ? 1 : -1;
        var segments = new List<List<Ps3RowViewModel>>();

        foreach (var row in Rows)
        {
            if (row.IsChild && !ShowCheckedOnly && segments.Count > 0)
                segments[^1].Add(row);
            else
                segments.Add([row]);
        }

        var sorted = segments.OrderBy(s => GetSortKey(s[0], column), Comparer<object?>.Create((a, b) => sign * CompareSortKeys(a, b)));

        Rows = [.. sorted.SelectMany(s => s)];

        return true;
    }

    private static object? GetSortKey(Ps3RowViewModel row, string column) => column switch
    {
        "Category" => (int)row.Item.Kind,
        "TitleId" => row.TitleId,
        "Region" => row.Region,
        "Name" => row.HasKoreanName ? row.KoreanName : row.Name,
        "Size" => row.Item.Size,
        _ => null
    };

    private static int CompareSortKeys(object? a, object? b) => a is string sa && b is string sb ? string.Compare(sa, sb, StringComparison.CurrentCultureIgnoreCase) : Comparer<object?>.Default.Compare(a, b);

    public void ToggleExpand(Ps3RowViewModel row)
    {
        if (row.IsChild || !row.HasChildren || row.Group == null)
            return;

        int index = Rows.IndexOf(row);

        if (index < 0)
            return;

        if (row.IsExpanded)
        {
            while (index + 1 < Rows.Count && Rows[index + 1].IsChild)
                Rows.RemoveAt(index + 1);

            row.IsExpanded = false;

            OnPropertyChanged(nameof(AllChecked));

            return;
        }

        int insertAt = index + 1;

        foreach (var child in row.Group.Dlcs)
            Rows.Insert(insertAt++, CreateRow(child, null, isChild: true));

        row.IsExpanded = true;

        OnPropertyChanged(nameof(AllChecked));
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

    public async Task StartAsync()
    {
        if (_checkedItems.Count == 0)
        {
            AppendLog(Loc.S.ErrNpsSelectItems, LogLevel.Error);
            await SoundPlayer.PlayErrorAsync();
            return;
        }

        if (string.IsNullOrWhiteSpace(OutputPath))
        {
            AppendLog(Loc.S.ErrSelectOutputFolder, LogLevel.Error);
            await SoundPlayer.PlayErrorAsync();
            return;
        }

        _totalSw.Restart();

        using (BeginWork())
        {
            try
            {
                CancellationTokenSource = new CancellationTokenSource();

                await ExecuteAsync(CancellationTokenSource.Token);
            }
            finally
            {
                CleanupTask();
            }
        }
    }

    private async Task ExecuteAsync(CancellationToken ct)
    {
        try
        {
            AppendLog(Loc.S.StatusDownloading, LogLevel.Highlight);

            var outputs = await Ps3PkgDownloadService.RunAsync([.. _checkedItems], OutputPath!, AppendLog, BuildProgressReporter(), ct);

            AppendLog(Loc.S.LogVitaAllDoneTitles(outputs.Count, _totalSw.Elapsed.ToString("mm\\:ss")), LogLevel.Ok);

            ClearChecked();

            await SoundPlayer.PlayCompleteAsync();

            OutputPath?.OpenFolder();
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
    }
}
