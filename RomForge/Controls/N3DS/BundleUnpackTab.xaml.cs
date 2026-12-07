using Common.Services;
using Common.Localization;
using RomForge.Core;
using RomForge.Core.Models.N3DS;
using RomForge.ViewModels.N3DS;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace RomForge.Controls.N3DS;

public partial class BundleUnpackTab : UserControl
{
    private BundleUnpackViewModel ViewModel => (BundleUnpackViewModel)DataContext;
    private readonly ListViewColumnSorter _sorter = new();

    public BundleUnpackTab()
    {
        InitializeComponent();

        DataContextChanged += BundleUnpackTab_DataContextChanged;
    }

    private void BundleUnpackTab_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is BundleUnpackViewModel oldVm)
            oldVm.ScrollToItemRequested -= OnScrollToItemRequested;

        if (e.NewValue is BundleUnpackViewModel newVm)
            newVm.ScrollToItemRequested += OnScrollToItemRequested;
    }

    private void OnScrollToItemRequested(BundleArchiveItem item) => Dispatcher.InvokeAsync(() => lvFiles.ScrollIntoView(item), DispatcherPriority.Background);

    private void LvFiles_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void LvFiles_Drop(object sender, DragEventArgs e)
    {
        if (ViewModel == null) 
            return;

        if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths)
            return;

        await ViewModel.AddPaths(paths);
    }

    private void LvFiles_KeyUp(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Delete) 
            return;

        var selected = lvFiles.SelectedItems.Cast<BundleArchiveItem>().ToList();

        ViewModel?.RemoveItems(selected);
    }

    private void GridViewColumnHeader_Click(object sender, RoutedEventArgs e) => _sorter.HandleHeaderClick(e, lvFiles);

    private async void BtnAddFiles_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel == null) 
            return;

        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = Loc.S.DialogSelectBundleToUnpack,
            Multiselect = true,
            Filter = $"{Loc.S.FilterBundleFiles}|*.bcci;*.bcia;*.bcxi"
        };

        if (dialog.ShowDialog() == true)
            await ViewModel.AddPaths(dialog.FileNames);
    }

    private async void BtnAddFolder_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel == null) 
            return;

        var dialog = new Ookii.Dialogs.Wpf.VistaFolderBrowserDialog
        {
            Description = Loc.S.DialogSelectFolderToAdd,
            UseDescriptionForTitle = true
        };

        if (dialog.ShowDialog() == true)
            await ViewModel.AddPaths([dialog.SelectedPath]);
    }

    private void BtnRemove_Click(object sender, RoutedEventArgs e)
    {
        var selected = lvFiles.SelectedItems.Cast<BundleArchiveItem>().ToList();

        ViewModel?.RemoveItems(selected);
    }

    private void BtnClear_Click(object sender, RoutedEventArgs e) => ViewModel?.ClearItems();

    private void LvFiles_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (lvFiles.SelectedItems.Count == 0)
            e.Handled = true;
    }

    private void MenuItem_OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        var selected = lvFiles.SelectedItems.Cast<BundleArchiveItem>().ToList();

        if (selected.Count == 0) 
            return;

        Path.GetDirectoryName(selected[0].FilePath)?.OpenFolder();
    }
}