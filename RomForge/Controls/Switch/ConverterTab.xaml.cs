using Common.Services;
using Common.Localization;
using Microsoft.Win32;
using RomForge.Core;
using RomForge.Core.Models.Switch;
using RomForge.ViewModels.Switch;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace RomForge.Controls.Switch;

public partial class ConverterTab : UserControl
{
    private ConverterMainViewModel ViewModel => (ConverterMainViewModel)DataContext;

    private readonly ListViewColumnSorter _sorter = new();

    public ConverterTab()
    {
        InitializeComponent();

        DataContextChanged += ConverterTab_DataContextChanged;
    }

    private void ConverterTab_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is ConverterMainViewModel oldVm)
            oldVm.ScrollToItemRequested -= OnScrollToItemRequested;

        if (e.NewValue is ConverterMainViewModel newVm)
            newVm.ScrollToItemRequested += OnScrollToItemRequested;
    }

    private void GuideDemo_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (GuideDemo.IsVisible)
            return;

        GuideDemoCombo1.SelectedIndex = 0;
        GuideDemoCombo2.SelectedIndex = 0;
    }

    private void OnScrollToItemRequested(ConverterFileItem item) => Dispatcher.InvokeAsync(() => lvFiles.ScrollIntoView(item), DispatcherPriority.Background);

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

        await ViewModel.AddPathsAsync(Utils.ExpandPaths(paths));
    }

    private void LvFiles_KeyUp(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Delete) 
            return;

        var selected = lvFiles.SelectedItems.Cast<ConverterFileItem>().ToList();

        ViewModel?.RemoveItems(selected);
    }

    private void GridViewColumnHeader_Click(object sender, RoutedEventArgs e) => _sorter.HandleHeaderClick(e, lvFiles);

    private async void BtnAddFiles_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel == null) 
            return;

        var dialog = new OpenFileDialog
        {
            Title = Loc.S.DialogSelectFileToConvert,
            Multiselect = true,
            Filter = $"{Loc.S.FilterFilesOfType("Switch")} (*.nsp;*.xci;*.nsz;*.xcz)|*.nsp;*.xci;*.nsz;*.xcz|{Loc.S.FilterAllFiles}|*.*"
        };

        if (dialog.ShowDialog() != true) 
            return;

        await ViewModel.AddPathsAsync(dialog.FileNames);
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

        if (dialog.ShowDialog() != true) 
            return;

        await ViewModel.AddPathsAsync(Utils.ExpandPaths([dialog.SelectedPath]));
    }

    private void BtnRemoveFile_Click(object sender, RoutedEventArgs e) => ViewModel?.RemoveItems([..lvFiles.SelectedItems.Cast<ConverterFileItem>()]);

    private void BtnRemoveAllFiles_Click(object sender, RoutedEventArgs e) => ViewModel?.ClearItems();

    private void LvFiles_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (lvFiles.SelectedItems.Count == 0)
            e.Handled = true;
    }

    private void MenuItem_OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        var selected = lvFiles.SelectedItems.Cast<ConverterFileItem>().FirstOrDefault();

        if (selected == null) 
            return;

        Path.GetDirectoryName(selected.FilePath)?.OpenFolder();
    }
}