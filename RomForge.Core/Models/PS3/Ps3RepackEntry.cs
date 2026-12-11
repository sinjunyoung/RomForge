using Common.Localization;
using Common.Services;
using RomForge.Core.ViewModels;
using System.IO;
using System.Windows.Media;

namespace RomForge.Core.Models.PS3;

public sealed class Ps3RepackEntry(string filePath, bool isIso, long totalBytes) : ViewModelBase
{
    private static readonly SolidColorBrush BaseBrush = CreateBrush(0x4F, 0x8E, 0xF7);
    private static readonly SolidColorBrush UpdateBrush = CreateBrush(0x3D, 0xD6, 0x8C);
    private static readonly SolidColorBrush DlcBrush = CreateBrush(0xC9, 0x7B, 0xF7);

    public string FilePath { get; } = filePath;

    public bool IsIso { get; } = isIso;

    public long TotalBytes { get; } = totalBytes;

    public Ps3TitleRole Role { get; init; } = Ps3TitleRole.Base;

    public string ContentId { get; init; } = string.Empty;

    public string TitleId { get; init; } = string.Empty;

    public string? TitleName { get; init; }

    public string Version { get; init; } = string.Empty;

    public ImageSource? Icon { get; init; }

    public string? PatchPath { get; set { SetProperty(ref field, value); OnPropertyChanged(nameof(PatchDisplay)); OnPropertyChanged(nameof(PatchIconSource)); } }

    public string? Key { get; set { SetProperty(ref field, value); } }

    public bool IsKeyEditable { get; set { SetProperty(ref field, value); } } = !isIso;

    public string PatchDisplay => string.IsNullOrEmpty(PatchPath) ? $"({Loc.S.LabelNone})" : PatchPath;

    public string PatchIconSource => string.IsNullOrEmpty(PatchPath) ? "/Assets/Images/NoPatch.png" : "/Assets/Images/Patch.png";

    public string Format => IsIso ? "ISO" : "PKG";

    public string Kind => Role switch
    {
        Ps3TitleRole.Update => Loc.S.ButtonFilterUpdate,
        Ps3TitleRole.Dlc => "DLC",
        _ => Loc.S.ButtonFilterGame,
    };

    public SolidColorBrush KindBackground => Role switch
    {
        Ps3TitleRole.Update => UpdateBrush,
        Ps3TitleRole.Dlc => DlcBrush,
        _ => BaseBrush,
    };

    public string DisplayName => string.IsNullOrWhiteSpace(TitleName) ? Path.GetFileName(FilePath) : TitleName;

    public string Detail => string.Join(" · ", new[] { TitleId, string.IsNullOrEmpty(Version) ? string.Empty : "v" + Version, Format }.Where(s => s.Length > 0));

    public string Size => FileSize.FormatSize(TotalBytes);

    private static SolidColorBrush CreateBrush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}