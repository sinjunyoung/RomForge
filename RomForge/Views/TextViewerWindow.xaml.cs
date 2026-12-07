using System.IO;
using System.Text;

namespace RomForge.Views;

public partial class TextViewerWindow : ViewerWindowBase
{
    public TextViewerWindow(string fileName, string path)
    {
        InitializeComponent();

        Title = fileName;
        TxtContent.Text = File.ReadAllText(path, Encoding.UTF8);
    }
}
