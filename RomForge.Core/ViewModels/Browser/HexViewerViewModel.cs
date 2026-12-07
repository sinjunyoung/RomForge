using Common.Services;
using RomForge.Core.Services.Browser;

namespace RomForge.Core.ViewModels.Browser;

public sealed class HexViewerViewModel(string fileName, HexRowSource rows, long length) : ViewModelBase
{
    public string FileName { get; } = fileName;

    public HexRowSource Rows { get; } = rows;

    public string SizeText { get; } = FileSize.FormatSize(length);

    public static IReadOnlyList<HexEncodingOption> Encodings => HexEncodingOption.All;

    public HexEncodingOption SelectedEncoding { get; set { SetProperty(ref field, value); } } = HexEncodingOption.Default;
}