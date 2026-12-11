using Common.Localization;
using Common.Models;
using RomForge.Core;
using RomForge.Core.Models.PS3;
using RomForge.ViewModels.PS3;
using Common.Services;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace RomForge.Controls.PS3;

public partial class RepackTab : UserControl
{
    private RepackMainViewModel ViewModel => (RepackMainViewModel)DataContext;

    public RepackTab() => InitializeComponent();

    private void Root_DragEnter(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void Root_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } items)
        {
            foreach (var item in items)
                await ViewModel.AddDroppedItemAsync(item);
        }

        e.Handled = true;
    }

    private void PatchDropTarget_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { ContextMenu: not null } fe)
            return;

        fe.ContextMenu.PlacementTarget = fe;
        fe.ContextMenu.IsOpen = true;
    }

    private void PatchMenu_SelectFolder_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: Ps3RepackEntry entry })
            return;

        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = Loc.S.DialogSelectKoreanPatchFolderFor(entry.DisplayName) };

        if (dlg.ShowDialog() == true)
            entry.PatchPath = dlg.FolderName;
    }

    private void PatchMenu_SelectArchive_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: Ps3RepackEntry entry })
            return;

        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = Loc.S.DialogSelectKoreanPatchArchiveFor(entry.DisplayName),
            Filter = $"{Loc.S.FilterArchiveFiles} (*.zip;*.7z)|*.zip;*.7z"
        };

        if (dlg.ShowDialog() == true)
            entry.PatchPath = dlg.FileName;
    }

    private void PatchMenu_SelectPkg_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: Ps3RepackEntry entry })
            return;

        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = Loc.S.DialogSelectKoreanPatchPkgFor(entry.DisplayName),
            Filter = "PKG (*.pkg)|*.pkg"
        };

        if (dlg.ShowDialog() == true)
            entry.PatchPath = dlg.FileName;
    }

    private void Key_PreviewDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Key_Drop(object sender, DragEventArgs e)
    {
        if (sender is TextBox { DataContext: Ps3RepackEntry entry } && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } paths)
            entry.Key = paths[0];

        e.Handled = true;
    }

    private void PatchDropTarget_DragEnter(object sender, DragEventArgs e)
    {
        e.Effects = Ps3PatchDropValidator.IsValidPatchDrop(e.Data) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void PatchDropTarget_DragLeave(object sender, DragEventArgs e) => e.Handled = true;

    private void PatchDropTarget_Drop(object sender, DragEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: Ps3RepackEntry entry })
            return;

        if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths || paths.Length == 0)
            return;

        if (Ps3PatchDropValidator.IsValidPatchPath(paths[0]))
            entry.PatchPath = paths[0];

        e.Handled = true;
    }

    private void BtnRemovePatch_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedEntry is { } selected)
            selected.PatchPath = null;
    }

    private void LvFiles_KeyUp(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete && ViewModel.SelectedEntry is { } selected)
            ViewModel.Entries.Remove(selected);
    }

    private void LvFiles_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (ViewModel.SelectedEntry == null)
            e.Handled = true;
    }

    private void MenuItem_OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedEntry is { } selected)
            Path.GetDirectoryName(selected.FilePath)?.OpenFolder();
    }

    private void BtnRemove_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedEntry is { } selected)
            ViewModel.Entries.Remove(selected);
    }

    private void BtnClear_Click(object sender, RoutedEventArgs e) => ViewModel.Entries.Clear();

    private async void BtnUnpack_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.IsLocked)
        {
            ViewModel.Cancel();
            return;
        }

        await ViewModel.StartAsync(BuildMode.UnpackOnly);
    }

    private async void BtnRebuild_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.IsLocked)
        {
            ViewModel.Cancel();
            return;
        }

        await ViewModel.StartAsync(BuildMode.RebuildOnly);
    }

    private async void BtnStart_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.IsLocked)
        {
            ViewModel.Cancel();
            return;
        }

        await ViewModel.StartAsync(BuildMode.FullProcess);
    }

    private void TxtOutputPath_PreviewDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } paths && Directory.Exists(paths[0]) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void TxtOutputPath_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } paths)
        {
            string droppedPath = paths[0];
            string? folderPath = Directory.Exists(droppedPath) ? droppedPath : Path.GetDirectoryName(droppedPath);

            if (!string.IsNullOrEmpty(folderPath) && Directory.Exists(folderPath))
                ViewModel.OutputPath = folderPath;
        }

        e.Handled = true;
    }
}