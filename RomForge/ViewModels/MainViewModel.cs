using Common.Localization;
using Common.Services;
using RomForge.Controls.Settings;
using RomForge.Controls.Util;
using RomForge.Core;
using RomForge.Core.Models;
using RomForge.Core.UI.Guide;
using RomForge.Core.UI.Helpers;
using RomForge.Core.ViewModels;
using RomForge.ViewModels.N3DS;
using RomForge.ViewModels.PS3;
using RomForge.ViewModels.PSP;
using RomForge.ViewModels.PSVita;
using RomForge.ViewModels.Settings;
using RomForge.ViewModels.Switch;
using RomForge.ViewModels.Util;
using RomForge.ViewModels.Wii;
using RomForge.ViewModels.WiiU;
using RomForge.Views;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Drawing;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;

namespace RomForge.ViewModels;

public class MainViewModel : ToolTabViewModel
{
    public static ImageSource? AppIcon
    {
        get
        {
            try
            {
                var exePath = Process.GetCurrentProcess().MainModule?.FileName;

                if (string.IsNullOrEmpty(exePath))
                    return null;

                using var icon = Icon.ExtractAssociatedIcon(exePath);

                if (icon == null)
                    return null;

                return Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            }
            catch
            {
                return null;
            }
        }
    }

    public static double LogBoxHeight { get => AppConfig.Instance.Common.LogBoxHeight; set { AppConfig.Instance.Common.LogBoxHeight = value; } }

    public IReadOnlyList<MainTabKey> TabKeys { get; }

    public Patch.PatchMainViewModel PatchVM => field ??= new Patch.PatchMainViewModel(async (file) => await MapsToHashAndProcess(file));

    public CompressMainViewModel CompressVM => field ??= CreateCompressVM();

    public ConvertMainViewModel UnifiedConvertVM => field ??= CreateConvertVM();

    public SwitchMainViewModel SwitchMainVM => field ??= new();

    public WiiUMainViewModel WiiUMainVM => field ??= new();

    public WiiMainViewModel WiiMainVM => field ??= new();

    public N3DSMainViewModel Main3DsVM => field ??= CreateN3DSVM();

    public PS3MainViewModel PS3MainVM => field ??= new();

    public PSVitaMainViewModel PSVitaMainVM => field ??= new();

    public PSPMainViewModel PSPMainVM => field ??= CreatePSPVM();

    public UtilMainViewModel UtilMainVM => field ??= new();

    public SettingsMainViewModel Settings { get; } = new();

    public int SelectedTabIndex
    {
        get;
        set
        {
            if (value < 0 || value >= TabKeys.Count)
                return;

            SetProperty(ref field, value);
            OnPropertyChanged(nameof(ActiveLogEntries));

            switch (Tools[field])
            {
                case SwitchMainViewModel switchVM:
                    switchVM.RefreshKeysStatus();
                    break;
                case WiiUMainViewModel wiiUVM:
                    wiiUVM.RefreshKeysStatus();
                    break;
                case N3DSMainViewModel n3dsVM:
                    n3dsVM.RefreshKeysStatus();
                    break;
            }
        }
    }

    public ToolTabViewModel SelectedViewModel
    {
        get => Tools[SelectedTabIndex];
        set
        {
            var index = Tools.IndexOf(value);

            if (index != -1)
                SelectedTabIndex = index;
        }
    }

    public ObservableCollection<LogEntry> ActiveLogEntries => SelectedViewModel.LogEntries;

    public static string AppVersion => $"{AppDomain.CurrentDomain.FriendlyName} - Ver {Utils.ToAppVersionString()}";

    public double TaskbarProgressValue { get; set => SetProperty(ref field, value); }

    public TaskbarItemProgressState TaskbarProgressState { get; set => SetProperty(ref field, value); } = TaskbarItemProgressState.None;

    public override IReadOnlyList<GuideStep>? BuildGuide() => SelectedViewModel?.BuildGuide();

    internal static MainViewModel? Current { get; set; }

    public MainViewModel()
    {
        Current = this;

        var layout = AppConfig.Instance.Layout;

        TabKeys = [.. MainTabInfo.All.Select(i => i.Key).Where(layout.IsVisible)];

        foreach (var key in TabKeys)
            Tools.Add(GetTool(key));

        foreach (var tool in Tools)
            RegisterChild(tool);
    }

    public ToolTabViewModel GetTool(MainTabKey key) => key switch
    {
        MainTabKey.Patch => PatchVM,
        MainTabKey.Compress => CompressVM,
        MainTabKey.Convert => UnifiedConvertVM,
        MainTabKey.Switch => SwitchMainVM,
        MainTabKey.WiiU => WiiUMainVM,
        MainTabKey.Wii => WiiMainVM,
        MainTabKey.N3DS => Main3DsVM,
        MainTabKey.PS3 => PS3MainVM,
        MainTabKey.PSVita => PSVitaMainVM,
        MainTabKey.PSP => PSPMainVM,
        MainTabKey.Util => UtilMainVM,
        MainTabKey.Settings => Settings,
        _ => throw new ArgumentOutOfRangeException(nameof(key))
    };

    private CompressMainViewModel CreateCompressVM()
    {
        var vm = new CompressMainViewModel();
        vm.RunNavigatePackingSettings += CompressVM_RunNavigatePackingSettings;
        return vm;
    }

    private ConvertMainViewModel CreateConvertVM()
    {
        var vm = new ConvertMainViewModel();
        vm.RunNavigateCerts += MainVM_RunNavigateCerts;
        return vm;
    }

    private N3DSMainViewModel CreateN3DSVM()
    {
        var vm = new N3DSMainViewModel();
        vm.RunNavigateCerts += MainVM_RunNavigateCerts;
        return vm;
    }

    private PSPMainViewModel CreatePSPVM()
    {
        var vm = new PSPMainViewModel();
        vm.RunNavigatePackingSettings += PS1MainVM_RunNavigatePackingSettings;
        return vm;
    }

    private void EnsureTracked(ToolTabViewModel vm)
    {
        if (Tools.Contains(vm))
            return;

        Tools.Add(vm);
        RegisterChild(vm);
        OnPropertyChanged(nameof(IsIdle));
    }

    public async Task MapsToHashAndProcess(string fileName)
    {
        EnsureTracked(UtilMainVM);

        var tab = new HashTab();

        await UtilMainVM.HashVM.AddPaths([fileName]);

        var window = new BaseToolWindow(UtilMainVM.HashVM, tab, Loc.S.TabCalculateHash);

        window.Show();

        if (UtilMainVM.HashVM.RunCommand.CanExecute(null))
            UtilMainVM.HashVM.RunCommand.Execute(null);
    }

    private void CompressVM_RunNavigatePackingSettings()
    {
        var tab = new CompressSettingsTab();
        var window = new BaseToolWindow(Settings.Compress, tab, Loc.S.TitleCompressSettings);

        window.Show();
    }

    private void MainVM_RunNavigateCerts(object? sender, EventArgs e)
    {
        EnsureTracked(UtilMainVM);

        var tab = new CertsTab();
        var window = new BaseToolWindow(UtilMainVM.CertsVM, tab, "CertsVM");

        window.Show();
    }

    private void PS1MainVM_RunNavigatePackingSettings(object? sender, EventArgs e)
    {
        var tab = new PSSettingsTab();
        var window = new BaseToolWindow(Settings.PS1, tab, Loc.S.TitlePspSettings);

        window.Show();
    }

    public static void SaveConfig() => AppConfig.Instance.Save();

    public bool IsAnyChildLocked()
    {
        if (Tools.Any(vm => vm.IsLocked))
            return true;


        foreach (var child in Tools)
        {
            if (child.Tools != null && child.Tools.Any(child => child.IsLocked))
                return true;
        }

        return false;
    }

    public static void SetTaskbarProgress(double value, TaskbarItemProgressState state = TaskbarItemProgressState.Normal)
    {
        if (Current == null) 
            return;

        var dispatcher = Application.Current?.Dispatcher;

        if (dispatcher != null && !dispatcher.CheckAccess())
        {
            dispatcher.Invoke(() => SetTaskbarProgress(value, state));
            return;
        }

        if (value <= 0 || state == TaskbarItemProgressState.None)
        {
            Current.TaskbarProgressState = TaskbarItemProgressState.None;
            Current.TaskbarProgressValue = 0;
        }
        else
        {
            Current.TaskbarProgressState = state;
            Current.TaskbarProgressValue = value / 100.0;

            if (state == TaskbarItemProgressState.Error)
                FlashTaskbar.FlashTaskbarIcon(Application.Current?.MainWindow!);
        }
    }

    public override void ClearLog() => ActiveLogEntries.Clear();
}