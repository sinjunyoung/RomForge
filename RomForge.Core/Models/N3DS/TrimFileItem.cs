namespace RomForge.Core.Models.N3DS;

public class TrimFileItem(string filePath) : DecryptorFileItem(filePath)
{
    public bool IsCard2 { get; set => SetProperty(ref field, value); }

    public long TrimmedSizeBytes
    {
        get;
        set
        {
            SetProperty(ref field, value);
            OnPropertyChanged(nameof(TrimmedSize));
            OnPropertyChanged(nameof(SavedSizeBytes));
            OnPropertyChanged(nameof(SavedSize));
        }
    }

    public string TrimmedSize => FormatSize(TrimmedSizeBytes);

    public long SavedSizeBytes => Math.Max(0, FileSizeBytes - TrimmedSizeBytes);

    public string SavedSize => SavedSizeBytes > 0 ? FormatSize(SavedSizeBytes) : "-";
}
