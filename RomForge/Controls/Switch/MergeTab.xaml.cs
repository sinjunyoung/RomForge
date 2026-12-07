using Common.Models;
using Common.Localization;
using RomForge.Core.Services;
using RomForge.ViewModels.Switch;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace RomForge.Controls.Switch;

public partial class MergeTab : UserControl
{
    private MergeMainViewModel ViewModel => (MergeMainViewModel)DataContext;

    private bool _guideHooked;

    public MergeTab()
    {
        InitializeComponent();

        Loaded += MergeTab_Loaded;
    }

    private void MergeTab_Loaded(object sender, RoutedEventArgs e)
    {
        if (_guideHooked || DataContext is not MergeMainViewModel vm)
            return;

        _guideHooked = true;
        vm.GuideFiles = fileMgr.GameFiles;
        vm.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(MergeMainViewModel.IsGuideDemoVisible))
                fileMgr.SetGuideDemo(vm.IsGuideDemoVisible);
        };
    }

    protected override void OnVisualParentChanged(DependencyObject oldParent)
    {
        base.OnVisualParentChanged(oldParent);

        if (VisualParent == null)
            ViewModel?.Cancel();
    }

    private void BtnBrowseOutput_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Ookii.Dialogs.Wpf.VistaFolderBrowserDialog
        {
            Description = Loc.S.HintSelectOutput,
            UseDescriptionForTitle = true
        };

        if (dlg.ShowDialog() == true)
            ViewModel.OutputPath = dlg.SelectedPath;
    }

    private async void BtnMergeStart_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.IsLocked)
        {
            ViewModel.Cancel();
            return;
        }

        if (!fileMgr.GameFiles.Any())
        {
            ViewModel.AppendLog(Loc.S.MainErrNoFiles, LogLevel.Error);
            await SoundPlayer.PlayErrorAsync();
            return;
        }

        if (!CommonListControl.KeyExists())
        {
            ViewModel.AppendLog(Loc.S.MainErrNoKeys, LogLevel.Error);
            await SoundPlayer.PlayErrorAsync();
            return;
        }

        if (fileMgr.GameFiles.Any(f => f.IsKeyMissing))
            await RecalcKeyMissingAsync();

        var orderedFiles = System.Windows.Data.CollectionViewSource.GetDefaultView(fileMgr.GameFiles).OfType<RomForge.Core.ViewModels.Switch.GameFile>().ToList();

        await ViewModel.MergeAsync(orderedFiles);
    }

    private Task RecalcKeyMissingAsync()
    {
        var tcs = new TaskCompletionSource();

        fileMgr.RecalcKeyMissingFiles(() => tcs.SetResult());

        return tcs.Task;
    }

    private void TxtOutputPath_PreviewDragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            if (e.Data.GetData(DataFormats.FileDrop) is string[] paths && paths.Length > 0 && Directory.Exists(paths[0]))
                e.Effects = DragDropEffects.Copy;
            else
                e.Effects = DragDropEffects.None;
        }
        else
            e.Effects = DragDropEffects.None;

        e.Handled = true;
    }

    private void TxtOutputPath_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            if (e.Data.GetData(DataFormats.FileDrop) is string[] paths && paths.Length > 0)
            {
                string droppedPath = paths[0];
                string? folderPath = Directory.Exists(droppedPath) ? droppedPath : Path.GetDirectoryName(droppedPath);

                if (!string.IsNullOrEmpty(folderPath) && Directory.Exists(folderPath))
                    ViewModel.OutputPath = folderPath;
            }
        }

        e.Handled = true;
    }
}