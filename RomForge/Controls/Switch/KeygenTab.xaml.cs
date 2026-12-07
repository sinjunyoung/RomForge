using RomForge.ViewModels.Switch;
using System.Windows;
using System.Windows.Controls;

namespace RomForge.Controls.Switch;

public partial class KeygenTab : UserControl
{
    private KeygenMainViewModel ViewModel => (KeygenMainViewModel)DataContext;

    private bool _guideHooked;

    public KeygenTab()
    {
        InitializeComponent();

        Loaded += KeygenTab_Loaded;
    }

    private void KeygenTab_Loaded(object sender, RoutedEventArgs e)
    {
        if (_guideHooked || DataContext is not KeygenMainViewModel vm)
            return;

        _guideHooked = true;
        vm.GuideFiles = fileMgr.GameFiles;
        vm.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(KeygenMainViewModel.IsGuideDemoVisible))
                fileMgr.SetGuideDemo(vm.IsGuideDemoVisible);
        };
    }

    protected override void OnVisualParentChanged(DependencyObject oldParent)
    {
        base.OnVisualParentChanged(oldParent);

        if (VisualParent == null)
            ViewModel?.Cancel();
    }

    private async void BtnStartWork_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel == null) 
            return;

        if (ViewModel.IsLocked)
            ViewModel.Cancel();
        else
            await ViewModel.ExecuteStartWorkAsync(fileMgr.GameFiles);
    }
}