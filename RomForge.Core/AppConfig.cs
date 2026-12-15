using Common.Models;
using RomForge.Core.Models;
using RomForge.Core.Services;
using RomForge.Core.Services.Switch;
using RomForge.Core.ViewModels;
using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RomForge.Core;

public class CommonConfig : ViewModelBase
{
    public double LogBoxHeight { get; set { SetProperty(ref field, value); } } = 130;

    public bool Topmost { get; set { SetProperty(ref field, value); } }
    
    public bool AutoCheckUpdate { get; set { SetProperty(ref field, value); } } = true;

    public string? Language { get; set { SetProperty(ref field, value); } } = null;

    public bool IsMuted { get; set { SetProperty(ref field, value); } }

    public double SoundVolume { get; set { SetProperty(ref field, value); } } = 50;

    public string CompleteSoundPath { get; set { SetProperty(ref field, value); } } = "complete.mp3";

    public string CancelSoundPath { get; set { SetProperty(ref field, value); } } = "cancel.mp3";

    public string ErrorSoundPath { get; set { SetProperty(ref field, value); } } = "error.mp3";
}

public class WindowConfig : ViewModelBase
{
    public double Left { get; set { SetProperty(ref field, value); } } = 100;

    public double Top { get; set { SetProperty(ref field, value); } } = 100;

    public double Width { get; set { SetProperty(ref field, value); } } = 900;

    public double Height { get; set { SetProperty(ref field, value); } } = 715;

    public bool IsMaximized { get; set { SetProperty(ref field, value); } } = false;
}

public class PatchConfig : ViewModelBase
{
    public bool AutoCompress { get; set { SetProperty(ref field, value); } }

    public bool NamingEnabled { get; set { SetProperty(ref field, value); } } = true;

    public string NamingFormat { get; set { SetProperty(ref field, value); } } = "{fileName} ({Lan1:code1}-{Lan2:code1}_v{Version}_{Date:yyMMdd})";

    public bool UseNormalPatchCustomOutputPath { get; set { SetProperty(ref field, value); } }

    public string? OutputPath { get; set { SetProperty(ref field, value); } }
}

public class ChdmanConfig : ViewModelBase
{
    public string Compression { get; set { SetProperty(ref field, value); } } = "zlib";
}

public class SwitchConfig : ViewModelBase
{
    public int CompressLevel { get; set { SetProperty(ref field, value); } } = 18;

    public int Lz4CompressLevel { get; set { SetProperty(ref field, value); } } = 9;

    public bool VerifyCompress { get; set { SetProperty(ref field, value); } } = false;

    public SwitchCompressionMode CompressionMode { get; set { SetProperty(ref field, value); } } = SwitchCompressionMode.Block;

    public bool ForceKeyGen0 { get; set { SetProperty(ref field, value); } } = false;

    public string? SaturnNspPath { get; set { SetProperty(ref field, value); } }

    public string RenameFormat { get; set { SetProperty(ref field, value); } } = RenameService.DefaultFormat;
}

public class AzaharConfig : ViewModelBase
{
    public AzaharCompressionMode CompressionMode { get; set { SetProperty(ref field, value); } } = AzaharCompressionMode.Fastest;
}

public class WiiGCConfig : ViewModelBase
{
    public int CompressLevel { get; set { SetProperty(ref field, value); } } = 18;
}

public class PS1Config : ViewModelBase
{
    public int CompressLevel { get; set { SetProperty(ref field, value); } } = 9;

    public bool UseGameIdMode { get; set { SetProperty(ref field, value); } } = false;

    public bool UseFileNameMode { get; set { SetProperty(ref field, value); } } = true;

    public bool UseUpperCase { get; set { SetProperty(ref field, value); } } = false;

    public bool IsHighQualityMode { get; set { SetProperty(ref field, value); } } = true;
}

public class TistoryConfig : ViewModelBase
{
    public string? SaveDirectory { get; set { SetProperty(ref field, value); } }

    public bool AutoExtractAfterDownload { get; set { SetProperty(ref field, value); } }
}

public class OutputFoldersConfig : ViewModelBase
{
    public string? SwitchRepackOutputPath { get; set { SetProperty(ref field, value); } }

    public string? SwitchMergeOutputPath { get; set { SetProperty(ref field, value); } }

    public string? SwitchSplitOutputPath { get; set { SetProperty(ref field, value); } }

    public string? WiiURepackOutputPath { get; set { SetProperty(ref field, value); } }

    public string? WiiUConvertOutputPath { get; set { SetProperty(ref field, value); } }

    public string? ThreeDsRepackOutputPath { get; set { SetProperty(ref field, value); } }

    public string? VitaOutputPath { get; set { SetProperty(ref field, value); } }

    public string? VitaConvertOutputPath { get; set { SetProperty(ref field, value); } }

    public string? VitaDecryptOutputPath { get; set { SetProperty(ref field, value); } }

    public string? Ps3DownloadOutputPath { get; set { SetProperty(ref field, value); } }

    public string? Ps3RepackOutputPath { get; set { SetProperty(ref field, value); } }

    public string? VitaDownloadOutputPath { get; set { SetProperty(ref field, value); } }

    public string? VitaPatchEmuRootPath { get; set { SetProperty(ref field, value); } }

    public string? VitaPatchEmuUx0Path { get; set { SetProperty(ref field, value); } }

    public string? VitaPatchEmuTexturesPath { get; set { SetProperty(ref field, value); } }

    public string? VitaPatchDeviceRootPath { get; set { SetProperty(ref field, value); } }

    public string? VitaPatchOutputPath { get; set { SetProperty(ref field, value); } }

    public bool UseCompressCustomOutputPath { get; set { SetProperty(ref field, value); } }

    public string? CompressOutputPath { get; set { SetProperty(ref field, value); } }

    public bool UseConvertCustomOutputPath { get; set { SetProperty(ref field, value); } }

    public string? ConvertOutputPath { get; set { SetProperty(ref field, value); } }

    public string? WiiOutputPath { get; set { SetProperty(ref field, value); } }

    public string? SwitchLz4MergeOutputPath { get; set { SetProperty(ref field, value); } }
}

public class VitaPatchConfig : ViewModelBase
{
    public string EnterButton { get; set { SetProperty(ref field, value); } } = "Circle";
}

public class VitaDownloadConfig : ViewModelBase
{
    public string? DownloadPath { get; set { SetProperty(ref field, value); } }

    public bool DeleteAfterInstall { get; set { SetProperty(ref field, value); } } = true;
}

public class KeyFilesConfig : ViewModelBase
{
    public string? SwitchProdKeysPath { get; set { SetProperty(ref field, value); } }

    public string? WiiUKeysPath { get; set { SetProperty(ref field, value); } }

    public string? N3dsAesKeysPath { get; set { SetProperty(ref field, value); } }

    public string? N3dsBoot9Path { get; set { SetProperty(ref field, value); } }

    public string? N3dsSeedDbPath { get; set { SetProperty(ref field, value); } }
}

public class LayoutConfig : ViewModelBase
{
    public bool ShowPatch { get; set { SetProperty(ref field, value); } } = true;

    public bool ShowCompress { get; set { SetProperty(ref field, value); } } = true;

    public bool ShowConvert { get; set { SetProperty(ref field, value); } } = true;

    public bool ShowSwitch { get; set { SetProperty(ref field, value); } } = true;

    public bool ShowWiiU { get; set { SetProperty(ref field, value); } } = true;

    public bool ShowWii { get; set { SetProperty(ref field, value); } } = true;

    public bool ShowN3DS { get; set { SetProperty(ref field, value); } } = true;

    public bool ShowPS3 { get; set { SetProperty(ref field, value); } } = true;

    public bool ShowPSVita { get; set { SetProperty(ref field, value); } } = true;

    public bool ShowPSP { get; set { SetProperty(ref field, value); } } = true;

    public bool ShowUtil { get; set { SetProperty(ref field, value); } } = true;

    public bool IsVisible(MainTabKey key) => key switch
    {
        MainTabKey.Patch => ShowPatch,
        MainTabKey.Compress => ShowCompress,
        MainTabKey.Convert => ShowConvert,
        MainTabKey.Switch => ShowSwitch,
        MainTabKey.WiiU => ShowWiiU,
        MainTabKey.Wii => ShowWii,
        MainTabKey.N3DS => ShowN3DS,
        MainTabKey.PS3 => ShowPS3,
        MainTabKey.PSVita => ShowPSVita,
        MainTabKey.PSP => ShowPSP,
        MainTabKey.Util => ShowUtil,
        _ => true
    };

    public void SetVisible(MainTabKey key, bool value)
    {
        switch (key)
        {
            case MainTabKey.Patch: ShowPatch = value; break;
            case MainTabKey.Compress: ShowCompress = value; break;
            case MainTabKey.Convert: ShowConvert = value; break;
            case MainTabKey.Switch: ShowSwitch = value; break;
            case MainTabKey.WiiU: ShowWiiU = value; break;
            case MainTabKey.Wii: ShowWii = value; break;
            case MainTabKey.N3DS: ShowN3DS = value; break;
            case MainTabKey.PS3: ShowPS3 = value; break;
            case MainTabKey.PSVita: ShowPSVita = value; break;
            case MainTabKey.PSP: ShowPSP = value; break;
            case MainTabKey.Util: ShowUtil = value; break;
        }
    }
}

public class AppConfig : ViewModelBase
{
    private static readonly string DefaultFilePath = Path.ChangeExtension(Environment.ProcessPath!, "config.json");
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private static readonly Lazy<AppConfig> _instance = new(() => new AppConfig().LoadInternal());
    public static AppConfig Instance => _instance.Value;

    public CommonConfig Common { get; set { SetProperty(ref field, value); } } = new();

    public WindowConfig Window { get; set { SetProperty(ref field, value); } } = new();

    public PatchConfig Patch { get; set { SetProperty(ref field, value); } } = new();

    public ChdmanConfig Chdman { get; set { SetProperty(ref field, value); } } = new();

    public SwitchConfig Switch { get; set { SetProperty(ref field, value); } } = new();

    public AzaharConfig Azahar { get; set { SetProperty(ref field, value); } } = new();

    public WiiGCConfig WiiGC { get; set { SetProperty(ref field, value); } } = new();

    public PS1Config PS1 { get; set { SetProperty(ref field, value); } } = new();

    public TistoryConfig Tistory { get; set { SetProperty(ref field, value); } } = new();

    public OutputFoldersConfig OutputFolders { get; set { SetProperty(ref field, value); } } = new();

    public VitaPatchConfig VitaPatch { get; set { SetProperty(ref field, value); } } = new();

    public VitaDownloadConfig VitaDownload { get; set { SetProperty(ref field, value); } } = new();

    public KeyFilesConfig KeyFiles { get; set { SetProperty(ref field, value); } } = new();

    public LayoutConfig Layout { get; set { SetProperty(ref field, value); } } = new();

    [JsonConstructor]
    private AppConfig() { }

    private AppConfig LoadInternal()
    {
        if (!File.Exists(DefaultFilePath))
        {
            Save();
            SubscribeToChanges();
            return this;
        }

        try
        {
            var json = ReadAllTextWithRetry(DefaultFilePath);
            var loaded = JsonSerializer.Deserialize<AppConfig>(json);

            if (loaded != null)
            {
                Common = loaded.Common ?? new();
                Window = loaded.Window ?? new();
                Patch = loaded.Patch ?? new();
                Chdman = loaded.Chdman ?? new();
                Switch = loaded.Switch ?? new();
                Azahar = loaded.Azahar ?? new();
                WiiGC = loaded.WiiGC ?? new();
                PS1 = loaded.PS1 ?? new();
                Tistory = loaded.Tistory ?? new();
                OutputFolders = loaded.OutputFolders ?? new();
                VitaPatch = loaded.VitaPatch ?? new();
                VitaDownload = loaded.VitaDownload ?? new();
                KeyFiles = loaded.KeyFiles ?? new();
                Layout = loaded.Layout ?? new();
            }
        }
        catch
        {
            try
            {
                File.Copy(DefaultFilePath, DefaultFilePath + ".bak", overwrite: true);
            }
            catch { }

            Save();
        }

        SubscribeToChanges();

        return this;
    }

    private static string ReadAllTextWithRetry(string path)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                return File.ReadAllText(path);
            }
            catch (IOException) when (attempt < 4)
            {
                Thread.Sleep(150);
            }
        }
    }

    private void SubscribeToChanges()
    {
        void AutoSave(object? s, PropertyChangedEventArgs e) => Save();

        Common.PropertyChanged += AutoSave;
        Window.PropertyChanged += AutoSave;
        Chdman.PropertyChanged += AutoSave;
        Switch.PropertyChanged += AutoSave;
        Azahar.PropertyChanged += AutoSave;
        WiiGC.PropertyChanged += AutoSave;
        Patch.PropertyChanged += AutoSave;
        PS1.PropertyChanged += AutoSave;
        Tistory.PropertyChanged += AutoSave;
        OutputFolders.PropertyChanged += AutoSave;
        VitaPatch.PropertyChanged += AutoSave;
        VitaDownload.PropertyChanged += AutoSave;
        Layout.PropertyChanged += AutoSave;
        KeyFiles.PropertyChanged += AutoSave;
        KeyFiles.PropertyChanged += (_, _) => KeyFileService.Apply(KeyFiles);

        KeyFileService.Apply(KeyFiles);
    }

    private static readonly object _saveLock = new();

    public void Save()
    {
        lock (_saveLock)
        {
            try
            {
                string tempPath = DefaultFilePath + ".tmp";

                File.WriteAllText(tempPath, JsonSerializer.Serialize(this, JsonOptions));
                File.Move(tempPath, DefaultFilePath, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}