using System.Windows;
using System.Windows.Media;

namespace RomForge.Core.UI.Guide;

public static class GuideTarget
{
    public static readonly DependencyProperty KeyProperty =
        DependencyProperty.RegisterAttached("Key", typeof(string), typeof(GuideTarget), new PropertyMetadata(null));

    public static string? GetKey(DependencyObject element) => (string?)element.GetValue(KeyProperty);

    public static void SetKey(DependencyObject element, string? value) => element.SetValue(KeyProperty, value);

    public static FrameworkElement? Find(DependencyObject root, string key)
    {
        if (root is FrameworkElement element && GetKey(element) == key && element.IsVisible && element.ActualWidth > 0 && element.ActualHeight > 0)
            return element;

        var count = VisualTreeHelper.GetChildrenCount(root);

        for (var i = 0; i < count; i++)
        {
            var found = Find(VisualTreeHelper.GetChild(root, i), key);

            if (found != null)
                return found;
        }

        return null;
    }
}
