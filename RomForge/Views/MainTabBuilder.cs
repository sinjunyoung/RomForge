using Common.Localization;
using RomForge.Core.Models;
using RomForge.ViewModels;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using CompressTab = RomForge.Controls.CompressTab;
using ConvertTab = RomForge.Controls.ConvertTab;
using N3DSTab = RomForge.Controls.N3DS.MainTab;
using PatchTab = RomForge.Controls.Patch.MainTab;
using PS3Tab = RomForge.Controls.PS3.MainTab;
using PSPTab = RomForge.Controls.PSP.MainTab;
using PSVitaTab = RomForge.Controls.PSVita.MainTab;
using SettingsTab = RomForge.Controls.Settings.MainTab;
using SwitchTab = RomForge.Controls.Switch.MainTab;
using UtilTab = RomForge.Controls.Util.MainTab;
using WiiTab = RomForge.Controls.Wii.MainTab;
using WiiUTab = RomForge.Controls.WiiU.MainTab;

namespace RomForge.Views;

public static class MainTabBuilder
{
    public static void Populate(TabControl tabControl, MainViewModel viewModel)
    {
        foreach (var key in viewModel.TabKeys)
        {
            var tab = new TabItem
            {
                Header = CreateHeader(MainTabInfo.Get(key)),
                Content = CreateContent(key, viewModel)
            };

            tab.SetBinding(UIElement.IsEnabledProperty, new Binding(nameof(MainViewModel.IsIdle)) { Source = viewModel });
            tabControl.Items.Add(tab);
        }

        tabControl.SetBinding(Selector.SelectedIndexProperty, new Binding(nameof(MainViewModel.SelectedTabIndex))
        {
            Source = viewModel,
            Mode = BindingMode.TwoWay
        });
    }

    private static StackPanel CreateHeader(MainTabInfo info)
    {
        var icon = new Image
        {
            Source = info.Icon,
            Width = 20,
            Height = 20,
            Margin = new Thickness(0, 0, 6, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center
        };

        var text = new TextBlock
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        if (info.LocalizedProperty != null)
            text.SetBinding(TextBlock.TextProperty, new Binding($"Current.{info.LocalizedProperty}") { Source = Loc.Instance });
        else
            text.Text = info.Title;

        var panel = new StackPanel { Orientation = Orientation.Horizontal };

        panel.Children.Add(icon);
        panel.Children.Add(text);

        return panel;
    }

    private static FrameworkElement CreateContent(MainTabKey key, MainViewModel viewModel) => key switch
    {
        MainTabKey.Patch => new PatchTab { DataContext = viewModel },
        MainTabKey.Compress => new CompressTab { DataContext = viewModel },
        MainTabKey.Convert => new ConvertTab { DataContext = viewModel },
        MainTabKey.Switch => new SwitchTab { DataContext = viewModel.GetTool(key) },
        MainTabKey.WiiU => new WiiUTab { DataContext = viewModel.GetTool(key) },
        MainTabKey.Wii => new WiiTab { DataContext = viewModel.GetTool(key) },
        MainTabKey.N3DS => new N3DSTab { DataContext = viewModel.GetTool(key) },
        MainTabKey.PS3 => new PS3Tab { DataContext = viewModel.GetTool(key) },
        MainTabKey.PSVita => new PSVitaTab { DataContext = viewModel.GetTool(key) },
        MainTabKey.PSP => new PSPTab { DataContext = viewModel.GetTool(key) },
        MainTabKey.Util => new UtilTab { DataContext = viewModel.GetTool(key) },
        MainTabKey.Settings => new SettingsTab { DataContext = viewModel.GetTool(key) },
        _ => throw new ArgumentOutOfRangeException(nameof(key))
    };
}