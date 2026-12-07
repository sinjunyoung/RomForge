using System.IO;
using System.Windows;
using System.Windows.Controls;
using RomForge.ViewModels.PSVita;

namespace RomForge.Controls.PSVita;

public partial class EmulatorPathsControl : UserControl
{
    public EmulatorPathsControl() => InitializeComponent();

    private void TxtPath_PreviewDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void TxtPath_Drop(object sender, DragEventArgs e)
    {
        e.Handled = true;

        if (sender is not TextBox { Tag: string key } || DataContext is not EmulatorPathsViewModel)
            return;

        if (e.Data.GetData(DataFormats.FileDrop) is not string[] { Length: > 0 } paths)
            return;

        string path = Directory.Exists(paths[0]) ? paths[0] : Path.GetDirectoryName(paths[0])!;

        switch (key)
        {
            case "Root":
                EmulatorPathsViewModel.RootPath = path;
                break;
            case "Ux0":
                EmulatorPathsViewModel.Ux0Path = path;
                break;
            default:
                EmulatorPathsViewModel.TexturesPath = path;
                break;
        }
    }
}