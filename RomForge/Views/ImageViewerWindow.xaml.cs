using System.IO;
using System.Windows.Media.Imaging;

namespace RomForge.Views;

public partial class ImageViewerWindow : ViewerWindowBase
{
    private ImageViewerWindow(string fileName, BitmapSource image)
    {
        InitializeComponent();

        Title = $"{fileName} ({image.PixelWidth}x{image.PixelHeight})";
        Img.Source = image;
    }

    public static ImageViewerWindow? TryCreate(string fileName, string path)
    {
        try
        {
            var image = new BitmapImage();

            using (var stream = File.OpenRead(path))
            {
                image.BeginInit();

                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;

                image.EndInit();
            }

            image.Freeze();

            return new ImageViewerWindow(fileName, image);
        }
        catch
        {
            return null;
        }
    }
}