using RomForge.Core.Services.Browser;
using RomForge.Core.ViewModels.Browser;
using System.IO;

namespace RomForge.Views;

public partial class HexViewerWindow : ViewerWindowBase
{
    private readonly HexRowSource _rows;

    public HexViewerWindow(string fileName, string path)
    {
        InitializeComponent();

        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.RandomAccess);

        _rows = new HexRowSource(stream);

        DataContext = new HexViewerViewModel(fileName, _rows, stream.Length);

        Closed += (_, _) => _rows.Dispose();
    }
}
