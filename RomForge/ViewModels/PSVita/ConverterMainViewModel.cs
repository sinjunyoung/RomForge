using Common.Localization;
using Common.Models;
using Common.Services;
using RomForge.Core;
using RomForge.Core.Services;
using RomForge.Core.Services.PSVita;
using RomForge.Core.UI.Command;
using RomForge.Core.UI.Guide;
using RomForge.Core.ViewModels.PSVita;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using Vita.Core.Models;
using Vita.Core.Services;

namespace RomForge.ViewModels.PSVita;

public class ConverterMainViewModel : ProgressToolTabViewModel
{
    private readonly Stopwatch _totalSw = new();

    public ObservableCollection<SourceRowViewModel> SourceRows { get; } = [];

    public string? OutputPath
    {
        get;
        set
        {
            SetProperty(ref field, value);
            OnPropertyChanged(nameof(OutputHintVisibility));

            AppConfig.Instance.OutputFolders.VitaConvertOutputPath = value;
        }
    }

    public Visibility OutputHintVisibility => string.IsNullOrWhiteSpace(OutputPath) ? Visibility.Visible : Visibility.Collapsed;

    public override bool HasHelpKey => true;

    public override IReadOnlyList<GuideStep>? BuildGuide() =>
    [
        new GuideStep("Vita.Converter.List", () => Loc.S.GuideVitaConverterList, this, () => SourceRows.Count > 0, () => IsGuideDemoVisible = SourceRows.Count == 0, () => IsGuideDemoVisible = false),
        new GuideStep("Vita.Converter.Key", () => Loc.S.GuideVitaConverterKey),
        new GuideStep("Vita.Converter.Buttons", () => Loc.S.GuideVitaButtons),
        new GuideStep("Vita.Converter.Format", () => Loc.S.GuideVitaFormat),
        new GuideStep("Vita.Converter.Output", () => Loc.S.GuideVitaOutput),
        new GuideStep("Vita.Converter.Start", () => Loc.S.GuideVitaConverterStart)
    ];

    public bool IsGuideDemoVisible
    {
        get;
        private set
        {
            SetProperty(ref field, value);
            OnPropertyChanged(nameof(EntriesHintVisibility));
        }
    }

    public Visibility EntriesHintVisibility => SourceRows.Count == 0 && !IsGuideDemoVisible ? Visibility.Visible : Visibility.Collapsed;

    public bool OutputZip { get; set { SetProperty(ref field, value); } } = true;

    public bool OutputFolder { get; set { SetProperty(ref field, value); } }

    public SourceRowViewModel? SelectedRow { get; set { SetProperty(ref field, value); } }

    public ICommand RemoveSelectedCommand { get; }

    public ICommand RemoveAllCommand { get; }

    public ICommand BrowseOutputCommand { get; }

    public ConverterMainViewModel()
    {
        OutputPath = OutputFolderDefaults.Resolve(AppConfig.Instance.OutputFolders.VitaConvertOutputPath);

        RemoveSelectedCommand = new RelayCommand(_ => RemoveRow(SelectedRow), _ => SelectedRow != null);
        RemoveAllCommand = new RelayCommand(_ => SourceRows.Clear(), _ => SourceRows.Count > 0);
        BrowseOutputCommand = new RelayCommand(_ => BrowseOutput());
        CancelCommand = new RelayCommand(_ => Cancel());

        var view = CollectionViewSource.GetDefaultView(SourceRows);

        view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(SourceRowViewModel.TitleId)));
        view.SortDescriptions.Add(new SortDescription(nameof(SourceRowViewModel.TitleId), ListSortDirection.Ascending));
        view.SortDescriptions.Add(new SortDescription(nameof(SourceRowViewModel.Category), ListSortDirection.Ascending));
        view.SortDescriptions.Add(new SortDescription(nameof(SourceRowViewModel.ContentIdSuffix), ListSortDirection.Ascending));

        SourceRows.CollectionChanged += (_, _) => OnPropertyChanged(nameof(EntriesHintVisibility));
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

    public async Task AddPathsAsync(IEnumerable<string> paths)
    {
        foreach (string path in ExpandPaths(paths))
        {
            if (!path.EndsWith(".pkg", StringComparison.OrdinalIgnoreCase))
            {
                AppendLog(Loc.S.LogVitaOnlyPkgAddable(Path.GetFileName(path)), LogLevel.Error);
                await SoundPlayer.PlayErrorAsync();
                continue;
            }

            if (SourceRows.Any(r => string.Equals(r.Path, path, StringComparison.OrdinalIgnoreCase)))
                continue;

            SourceRowViewModel row;

            try
            {
                row = await Task.Run(() => SourceRowViewModel.FromPkg(path));
            }
            catch (Exception ex)
            {
                AppendLog(Loc.S.LogFileAnalyzeFailed(Path.GetFileName(path), ex.Message), LogLevel.Error);
                await SoundPlayer.PlayErrorAsync();
                continue;
            }

            ApplyLicenseFile(row, path);
            AddOrReplaceRow(row);

            _ = row.LoadMetadataAsync();
        }
    }

    private static IEnumerable<string> ExpandPaths(IEnumerable<string> paths)
    {
        foreach (string path in paths)
        {
            if (Directory.Exists(path))
            {
                foreach (string file in Directory.EnumerateFiles(path, "*.pkg", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                    yield return file;
            }
            else if (File.Exists(path))
                yield return path;
        }
    }

    private static void ApplyLicenseFile(SourceRowViewModel? row, string pkgPath)
    {
        if (row == null)
            return;

        string? license = LicenseResolver.Resolve(row.License, pkgPath, row.Category, row.TitleId, row.ContentIdSuffix);

        if (!string.IsNullOrEmpty(license))
            row.License = license;
    }

    private void AddOrReplaceRow(SourceRowViewModel newRow)
    {
        var duplicate = newRow.Category == ContentCategory.Addcont
            ? SourceRows.FirstOrDefault(r => r.Category == ContentCategory.Addcont && string.Equals(r.TitleId, newRow.TitleId, StringComparison.OrdinalIgnoreCase) && string.Equals(r.ContentIdSuffix, newRow.ContentIdSuffix, StringComparison.OrdinalIgnoreCase))
            : SourceRows.FirstOrDefault(r => r.Category == newRow.Category && string.Equals(r.TitleId, newRow.TitleId, StringComparison.OrdinalIgnoreCase));

        if (duplicate != null)
        {
            AppendLog(Loc.S.LogVitaReplacedDuplicate(duplicate.FileName, newRow.FileName, newRow.TitleId, newRow.Category));
            SourceRows.Remove(duplicate);
        }

        SourceRows.Add(newRow);
    }

    private void RemoveRow(SourceRowViewModel? row)
    {
        if (row != null)
            SourceRows.Remove(row);
    }

    public async Task StartAsync()
    {
        if (string.IsNullOrWhiteSpace(OutputPath))
        {
            AppendLog(Loc.S.ErrSelectOutputFolder, LogLevel.Error);
            await SoundPlayer.PlayErrorAsync();
            return;
        }

        if (SourceRows.Count == 0)
        {
            AppendLog(Loc.S.ErrVitaAddPkgFiles, LogLevel.Error);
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
            var output = OutputZip ? PkgConvertOutput.Zip : PkgConvertOutput.Folder;
            var entries = SourceRows.Select(r => r.ToBatchEntry()).ToList();

            AppendLog(Loc.S.LogVitaConvertingNoNpDrm(OutputZip ? "zip" : Loc.S.LabelFolder), LogLevel.Highlight);

            var outputs = await NoNpDrmConvertService.ConvertAsync(entries, OutputPath!, output, AppendLog, BuildProgressReporter(), null, ct);

            AppendLog(Loc.S.LogVitaAllDoneTitles(outputs.Count, _totalSw.Elapsed.ToString("mm\\:ss")), LogLevel.Ok);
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