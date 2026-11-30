using RomForge.ViewModels.PSVita;
using System.Windows;
using System.Windows.Controls;

namespace RomForge.Controls.PSVita;

public partial class PkgBrowserTab : UserControl
{
    private PkgBrowserMainViewModel ViewModel => (PkgBrowserMainViewModel)DataContext;

    public PkgBrowserTab() => InitializeComponent();

    private void License_PreviewDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void License_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files)
            ViewModel.License = files[0];

        e.Handled = true;
    }
}
