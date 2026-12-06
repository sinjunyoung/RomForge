using Common.Localization;
using System.ComponentModel;
using System.Windows.Data;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace RomForge.Core.UI.Guide;

public sealed class GuideOverlay : Grid
{
    private readonly Path _dim = new() { Fill = new SolidColorBrush(Color.FromArgb(170, 0, 0, 0)) };

    private readonly Border _ring = new()
    {
        BorderBrush = new SolidColorBrush(Color.FromRgb(255, 170, 0)),
        BorderThickness = new Thickness(3),
        CornerRadius = new CornerRadius(8),
        IsHitTestVisible = false,
        HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Top
    };

    private readonly Border _bubble = new()
    {
        Background = new SolidColorBrush(Color.FromRgb(0x25, 0x25, 0x26)),
        BorderBrush = new SolidColorBrush(Color.FromRgb(0x3F, 0x3F, 0x46)),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(10),
        Padding = new Thickness(14),
        MaxWidth = 320,
        HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Top,
        Effect = new DropShadowEffect { BlurRadius = 14, Opacity = 0.5, ShadowDepth = 2 }
    };

    private readonly TextBlock _text = new() { TextWrapping = TextWrapping.Wrap, FontSize = 13, Foreground = new SolidColorBrush(Color.FromRgb(0xDC, 0xDC, 0xDC)) };
    private readonly ScrollViewer _scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private readonly TextBlock _counter = new() { FontSize = 11, Foreground = new SolidColorBrush(Color.FromRgb(0x88, 0x88, 0x88)), Margin = new Thickness(0, 0, 0, 6) };
    private readonly Button _prev = new() { Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 6, 0), Visibility = Visibility.Collapsed };
    private readonly Button _next = new() { Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 6, 0) };
    private readonly Button _close = new() { Padding = new Thickness(12, 5, 12, 5) };
    private readonly Stack<int> _history = [];

    private readonly FrameworkElement _scope;
    private readonly IReadOnlyList<GuideStep> _steps;
    private int _index = -1;
    private bool _advancing;
    private FrameworkElement? _target;
    private GuideStep? _current;
    private Rect _lastRect = Rect.Empty;
    private Size _lastSize;

    private GuideOverlay(FrameworkElement scope, IReadOnlyList<GuideStep> steps)
    {
        _scope = scope;
        _steps = steps;

        if (Application.Current?.TryFindResource("RunButton") is Style runStyle)
            _next.Style = runStyle;

        if (Application.Current?.TryFindResource("GrayButton") is Style grayStyle)
        {
            _close.Style = grayStyle;
            _prev.Style = grayStyle;
        }

        _prev.Content = CreateIcon(button: _prev, "M 8 1 L 2 7 L 8 13");
        _next.Content = CreateIcon(button: _next, "M 2 1 L 8 7 L 2 13");
        _close.Content = new Image { Source = new BitmapImage(new Uri("pack://application:,,,/Assets/Images/Clear.png")), Width = 24, Height = 24 };

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };

        buttons.Children.Add(_prev);
        buttons.Children.Add(_next);
        buttons.Children.Add(_close);

        _scroll.Content = _text;

        var panel = new Grid();

        panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        panel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        SetRow(_counter, 0);
        SetRow(_scroll, 1);
        SetRow(buttons, 2);

        panel.Children.Add(_counter);
        panel.Children.Add(_scroll);
        panel.Children.Add(buttons);

        _bubble.Child = panel;

        Children.Add(_dim);
        Children.Add(_ring);
        Children.Add(_bubble);

        Focusable = true;

        _prev.Click += (_, _) => Retreat();
        _next.Click += (_, _) => Advance();
        _close.Click += (_, _) => Close();
        LayoutUpdated += (_, _) => Reposition();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
                Close();
        };

        _ring.BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, 0.25, TimeSpan.FromMilliseconds(600))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever
        });
    }

    public static void Start(Grid host, IReadOnlyList<GuideStep> steps, int row, int rowSpan)
    {
        foreach (var old in host.Children.OfType<GuideOverlay>().ToList())
            old.Close();

        var overlay = new GuideOverlay(host, steps);

        SetRow(overlay, row);
        SetRowSpan(overlay, rowSpan);
        host.Children.Add(overlay);
        overlay.Focus();
        overlay.Advance();
    }

    private static Path CreateIcon(Button button, string data)
    {
        var path = new Path
        {
            Data = Geometry.Parse(data),
            StrokeThickness = 2.5,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Width = 12,
            Height = 14,
            Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Center
        };

        path.SetBinding(Shape.StrokeProperty, new Binding(nameof(Control.Foreground)) { Source = button });

        return path;
    }

    private void Advance()
    {
        var shown = _current != null ? _index : -1;

        Detach();

        if (shown >= 0)
            _history.Push(shown);

        ShowFromIndex();
    }

    private void Retreat()
    {
        if (_history.Count == 0)
            return;

        Detach();

        _index = _history.Pop() - 1;

        ShowFromIndex();
    }

    private void ShowFromIndex()
    {
        while (++_index < _steps.Count)
        {
            var step = _steps[_index];

            if (step.OnEnter != null)
            {
                step.OnEnter();
                _scope.UpdateLayout();
            }

            var target = GuideTarget.Find(_scope, step.TargetKey);

            if (target == null)
            {
                step.OnExit?.Invoke();

                continue;
            }

            _current = step;
            _target = target;
            _text.Text = step.Text();
            _counter.Text = $"{_index + 1} / {_steps.Count}";

            var isLast = _index == _steps.Count - 1;

            _next.Content = CreateIcon(_next, isLast ? "M 1 7 L 5 11 L 13 2" : "M 2 1 L 8 7 L 2 13");
            _next.ToolTip = isLast ? Loc.S.GuideButtonDone : Loc.S.GuideButtonNext;
            _prev.ToolTip = Loc.S.GuideButtonPrevious;
            _close.ToolTip = Loc.S.GuideButtonClose;
            _prev.Visibility = _history.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            _lastRect = Rect.Empty;

            if (step.Source != null && step.IsCompleted != null)
                step.Source.PropertyChanged += OnSourceChanged;

            target.BringIntoView();
            Reposition();

            return;
        }

        Close();
    }

    private void OnSourceChanged(object? sender, PropertyChangedEventArgs e)
    {
        var step = _current;

        if (_advancing || step?.IsCompleted?.Invoke() != true)
            return;

        _advancing = true;

        Dispatcher.BeginInvoke(() =>
        {
            _advancing = false;

            if (_current == step)
                Advance();
        });
    }

    private void Detach()
    {
        var step = _current;

        if (step?.Source != null)
            step.Source.PropertyChanged -= OnSourceChanged;

        _current = null;
        _target = null;

        step?.OnExit?.Invoke();
    }

    private void Close()
    {
        Detach();
        (Parent as Panel)?.Children.Remove(this);
    }

    private void Reposition()
    {
        if (_target == null || !_target.IsVisible || ActualWidth <= 0 || ActualHeight <= 0)
            return;

        Rect rect;

        try
        {
            rect = _target.TransformToVisual(this).TransformBounds(new Rect(0, 0, _target.ActualWidth, _target.ActualHeight));
        }
        catch (InvalidOperationException)
        {
            return;
        }

        rect.Inflate(6, 6);

        var size = new Size(ActualWidth, ActualHeight);

        if (rect == _lastRect && size == _lastSize)
            return;

        _lastRect = rect;
        _lastSize = size;

        _dim.Data = new CombinedGeometry(
            GeometryCombineMode.Exclude,
            new RectangleGeometry(new Rect(0, 0, size.Width, size.Height)),
            new RectangleGeometry(rect, 8, 8));

        _ring.Margin = new Thickness(rect.Left, rect.Top, 0, 0);
        _ring.Width = rect.Width;
        _ring.Height = rect.Height;

        const double gap = 12;

        var isLarge = rect.Height > size.Height * 0.4;

        _bubble.Margin = new Thickness(0);
        _bubble.MaxHeight = double.PositiveInfinity;
        _bubble.Measure(new Size(size.Width, double.PositiveInfinity));

        var natural = _bubble.DesiredSize;
        var full = Math.Max(120, size.Height - gap * 2);

        if (isLarge)
        {
            _bubble.HorizontalAlignment = HorizontalAlignment.Right;
            _bubble.VerticalAlignment = VerticalAlignment.Bottom;
            _bubble.MaxHeight = full;
            _bubble.Margin = new Thickness(0, 0, gap, gap);

            return;
        }

        var spaceBelow = size.Height - rect.Bottom - gap * 2;
        var spaceAbove = rect.Top - gap * 2;
        var left = Math.Clamp(rect.Left, gap, Math.Max(gap, size.Width - natural.Width - gap));

        _bubble.HorizontalAlignment = HorizontalAlignment.Left;

        if (natural.Height <= spaceBelow || (natural.Height > spaceAbove && spaceBelow >= spaceAbove && spaceBelow >= 120))
        {
            _bubble.VerticalAlignment = VerticalAlignment.Top;
            _bubble.MaxHeight = spaceBelow;
            _bubble.Margin = new Thickness(left, rect.Bottom + gap, 0, 0);
        }
        else if (natural.Height <= spaceAbove || spaceAbove >= 120)
        {
            _bubble.VerticalAlignment = VerticalAlignment.Bottom;
            _bubble.MaxHeight = spaceAbove;
            _bubble.Margin = new Thickness(left, 0, 0, size.Height - rect.Top + gap);
        }
        else
        {
            _bubble.VerticalAlignment = VerticalAlignment.Bottom;
            _bubble.MaxHeight = full;
            _bubble.Margin = new Thickness(left, 0, 0, gap);
        }
    }
}