using Common.Localization;
using RomForge.Core.Models;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RomForge.ViewModels;

public sealed class MainTabInfo(MainTabKey key, string iconPath, Func<string> title, string? localizedProperty = null)
{
    public static IReadOnlyList<MainTabInfo> All { get; } =
    [
        new(MainTabKey.Patch, "/Assets/Images/Patch.png", () => Loc.S.TabPatch, nameof(LocalizedStrings.TabPatch)),
        new(MainTabKey.Compress, "/Assets/Images/Compressed.png", () => Loc.S.LabelCompression, nameof(LocalizedStrings.LabelCompression)),
        new(MainTabKey.Convert, "/Assets/Images/Convert.png", () => Loc.S.TabConvert, nameof(LocalizedStrings.TabConvert)),
        new(MainTabKey.Switch, "/Assets/Images/Switch.png", () => "Switch"),
        new(MainTabKey.WiiU, "/Assets/Images/WiiU.png", () => "WiiU"),
        new(MainTabKey.Wii, "/Assets/Images/Wii.png", () => "Wii"),
        new(MainTabKey.N3DS, "/Assets/Images/3DS.png", () => "3DS"),
        new(MainTabKey.PS3, "/Assets/Images/PS3.png", () => "PS3"),
        new(MainTabKey.PSVita, "/Assets/Images/Vita.png", () => "PS Vita"),
        new(MainTabKey.PSP, "/Assets/Images/PSP.png", () => "PSP"),
        new(MainTabKey.Util, "/Assets/Images/Utility.png", () => Loc.S.TabUtil, nameof(LocalizedStrings.TabUtil)),
        new(MainTabKey.Settings, "/RomForge.Core;component/Assets/Images/Settings.png", () => Loc.S.TabSettings, nameof(LocalizedStrings.TabSettings))
    ];

    public static MainTabInfo Get(MainTabKey key) => All.First(i => i.Key == key);

    public MainTabKey Key { get; } = key;

    public string Title => title();

    public string? LocalizedProperty { get; } = localizedProperty;

    public ImageSource Icon => field ??= new BitmapImage(new Uri("pack://application:,,," + iconPath, UriKind.Absolute));
}