using RomForge.ViewModels.PS3;
using System.Windows;
using System.Windows.Controls;

namespace RomForge.Controls.PS3;

public partial class MainTab : UserControl
{
    public MainTab() => InitializeComponent();

    private void Rap_PreviewDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Rap_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files && DataContext is PS3MainViewModel vm)
            vm.BrowserVM.RapPath = files[0];

        e.Handled = true;
    }
}
