using RomForge.Core.ViewModels.Browser;
using RomForge.ViewModels;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace RomForge.Controls;

public partial class FileBrowserControl : UserControl
{
    private const double LockColumnWidth = 40;

    public static readonly DependencyProperty DropHintProperty = DependencyProperty.Register(nameof(DropHint), typeof(string), typeof(FileBrowserControl), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty OptionsContentProperty = DependencyProperty.Register(nameof(OptionsContent), typeof(object), typeof(FileBrowserControl), new PropertyMetadata(null));

    public static readonly DependencyProperty ShowLockColumnProperty = DependencyProperty.Register(nameof(ShowLockColumn), typeof(bool), typeof(FileBrowserControl), new PropertyMetadata(true, OnShowLockColumnChanged));

    public string DropHint
    {
        get => (string)GetValue(DropHintProperty);
        set => SetValue(DropHintProperty, value);
    }

    public object? OptionsContent
    {
        get => GetValue(OptionsContentProperty);
        set => SetValue(OptionsContentProperty, value);
    }

    public bool ShowLockColumn
    {
        get => (bool)GetValue(ShowLockColumnProperty);
        set => SetValue(ShowLockColumnProperty, value);
    }

    private FileBrowserViewModelBase ViewModel => (FileBrowserViewModelBase)DataContext;

    public FileBrowserControl()
    {
        InitializeComponent();

        ApplyLockColumn();
    }

    private static void OnShowLockColumnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((FileBrowserControl)d).ApplyLockColumn();

    private void ApplyLockColumn() => LockColumn.Width = ShowLockColumn ? LockColumnWidth : 0;

    private void Root_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.XButton1)
        {
            ViewModel.GoBack();
            e.Handled = true;
        }
        else if (e.ChangedButton == MouseButton.XButton2)
        {
            ViewModel.GoForward();
            e.Handled = true;
        }
    }

    private void Root_DragEnter(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void Root_Drop(object sender, DragEventArgs e)
    {
        e.Handled = true;

        if (e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] files)
            await ViewModel.OpenDroppedAsync(files);
    }

    private void HeaderCheck_Click(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox checkBox)
            ViewModel.SetCurrentChecked(checkBox.IsChecked == true);
    }

    private void Item_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not ListViewItem item)
            return;

        LvItems.SelectedItems.Clear();

        item.IsSelected = true;
    }

    private async void LvItems_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is CheckBox || (e.OriginalSource as FrameworkElement)?.TemplatedParent is CheckBox)
            return;

        if (LvItems.SelectedItem is BrowserItemViewModel item)
            await ViewModel.OpenItemAsync(item);
    }

    private async void LvItems_KeyUp(object sender, KeyEventArgs e)
    {
        bool alt = Keyboard.Modifiers.HasFlag(ModifierKeys.Alt);
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;

        if (alt && key == Key.Left || !alt && key == Key.Back)
            ViewModel.GoBack();
        else if (alt && key == Key.Right)
            ViewModel.GoForward();
        else if (alt && key == Key.Up)
            ViewModel.GoUp();
        else if (key == Key.Enter && LvItems.SelectedItem is BrowserItemViewModel item)
            await ViewModel.OpenItemAsync(item);
    }

    private async void MenuSaveAs_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as MenuItem)?.Parent is ContextMenu { PlacementTarget: FrameworkElement { DataContext: BrowserItemViewModel item } })
            await ViewModel.SaveItemAsync(item);
    }
}
