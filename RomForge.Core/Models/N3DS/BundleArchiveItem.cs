using RomForge.Core.ViewModels;
using System.Windows.Media;

namespace RomForge.Core.Models.N3DS;

public class BundleArchiveItem(string filePath) : FileItemBase(filePath)
{
    public int EntryCount { get; set => SetProperty(ref field, value); }

    public Brush ExtensionBackground => ExtensionColorMap.Resolve(Extension, ColorMap);

    private static readonly Dictionary<string, string> ColorMap = new()
    {
        ["bcci"] = "#FFCE73",
        ["bcia"] = "#C96F2C",
        ["bcxi"] = "#FFE094",
    };

    protected override string FormatSize(long bytes) => Common.Services.FileSize.FormatSize(bytes);
}
