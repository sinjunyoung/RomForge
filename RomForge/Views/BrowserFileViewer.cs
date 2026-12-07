using RomForge.Core.Services.Browser;
using System.Windows;

namespace RomForge.Views;

public static class BrowserFileViewer
{
    public static void Show(Window? owner, string fileName, string path, BrowserViewKind kind)
    {
        Window window = kind switch
        {
            BrowserViewKind.Image => (Window?)ImageViewerWindow.TryCreate(fileName, path) ?? new HexViewerWindow(fileName, path),
            BrowserViewKind.Text => new TextViewerWindow(fileName, path),
            _ => new HexViewerWindow(fileName, path)
        };

        if (owner is { IsLoaded: true })
            window.Owner = owner;

        window.ShowDialog();
    }
}
