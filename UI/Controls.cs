using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Clipr.UI;

/// <summary>Row of color dots; the selection ring springs onto the chosen one.</summary>
public sealed class SwatchPicker : StackPanel
{
    private readonly List<(Ellipse ring, string hex)> _items = new();
    public event Action<string>? Picked;

    public SwatchPicker(IEnumerable<Theme.AccentOption> options, string selectedHex)
    {
        Orientation = Orientation.Horizontal;
        foreach (var o in options)
        {
            var color = Theme.Parse(o.Hex);
            var ring = new Ellipse
            {
                Width = 32, Height = 32, StrokeThickness = 2, Stroke = new SolidColorBrush(color),
                RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform(0.6, 0.6), Opacity = 0,
            };
            var dot = new Ellipse { Width = 22, Height = 22, Fill = new SolidColorBrush(color) };
            var dotScale = new ScaleTransform(1, 1);
            dot.RenderTransformOrigin = new Point(0.5, 0.5);
            dot.RenderTransform = dotScale;
            var cell = new Grid { Width = 34, Height = 34, Margin = new Thickness(0, 0, 6, 0), Cursor = Cursors.Hand, Background = Brushes.Transparent, ToolTip = Lang.T(o.Name) };
            cell.Children.Add(ring);
            cell.Children.Add(dot);
            cell.MouseEnter += (_, _) => { Ui.Animate(dotScale, ScaleTransform.ScaleXProperty, 1.15, 180); Ui.Animate(dotScale, ScaleTransform.ScaleYProperty, 1.15, 180); };
            cell.MouseLeave += (_, _) => { Ui.Animate(dotScale, ScaleTransform.ScaleXProperty, 1, 220); Ui.Animate(dotScale, ScaleTransform.ScaleYProperty, 1, 220); };
            string hex = o.Hex;
            cell.MouseLeftButtonUp += (_, _) => { Select(hex); Picked?.Invoke(hex); };
            _items.Add((ring, hex));
            Children.Add(cell);
        }
        Select(selectedHex, animate: false);
    }

    private void Select(string hex, bool animate = true)
    {
        foreach (var (ring, h) in _items)
        {
            bool on = string.Equals(h, hex, StringComparison.OrdinalIgnoreCase);
            var st = (ScaleTransform)ring.RenderTransform;
            var ease = on ? (IEasingFunction)new ElasticEase { Oscillations = 1, Springiness = 4, EasingMode = EasingMode.EaseOut } : Ui.Out;
            double ms = animate ? (on ? 520 : 200) : 1;
            Ui.Animate(st, ScaleTransform.ScaleXProperty, on ? 1 : 0.6, ms, ease);
            Ui.Animate(st, ScaleTransform.ScaleYProperty, on ? 1 : 0.6, ms, ease);
            Ui.Animate(ring, OpacityProperty, on ? 1 : 0, animate ? 200 : 1);
        }
    }
}

/// <summary>Minimal slider: track, accent fill, knob that grows while dragged.</summary>
public sealed class VolumeSlider : Grid
{
    private readonly Border _fill;
    private readonly Ellipse _knob;
    private readonly TranslateTransform _knobMove = new();
    private readonly ScaleTransform _knobScale = new(1, 1);
    private readonly TextBlock _label;
    private double _value; // 0..max
    private readonly double _max;
    private bool _dragging;

    public event Action<int>? Changed;   // while dragging
    public event Action<int>? Committed; // on release

    public VolumeSlider(int value, int max = 100)
    {
        _max = max;
        Width = 220;
        Height = 28;
        Cursor = Cursors.Hand;
        Background = Brushes.Transparent;
        ColumnDefinitions.Add(new ColumnDefinition());
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });

        var track = new Grid { Height = 6, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0) };
        track.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = Ui.Brush("Surface3") });
        _fill = new Border { CornerRadius = new CornerRadius(3), Background = Ui.Brush("Accent"), HorizontalAlignment = HorizontalAlignment.Left };
        track.Children.Add(_fill);
        _knob = new Ellipse
        {
            Width = 16, Height = 16, Fill = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0), RenderTransformOrigin = new Point(0.5, 0.5),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 6, ShadowDepth = 1, Opacity = 0.4 },
        };
        var tg = new TransformGroup();
        tg.Children.Add(_knobScale);
        tg.Children.Add(_knobMove);
        _knob.RenderTransform = tg;
        var area = new Grid();
        area.Children.Add(track);
        area.Children.Add(_knob);
        Children.Add(area);

        _label = new TextBlock { Foreground = Ui.Brush("SubText"), FontSize = 13, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
        SetColumn(_label, 1);
        Children.Add(_label);

        _value = Math.Clamp(value, 0, _max);
        area.SizeChanged += (_, _) => Layout(area);
        area.MouseLeftButtonDown += (_, e) => { _dragging = true; area.CaptureMouse(); Grow(true); Move(area, e.GetPosition(area).X); };
        area.MouseMove += (_, e) => { if (_dragging) Move(area, e.GetPosition(area).X); };
        area.MouseLeftButtonUp += (_, _) =>
        {
            if (!_dragging) return;
            _dragging = false;
            area.ReleaseMouseCapture();
            Grow(false);
            Committed?.Invoke((int)Math.Round(_value));
        };
    }

    private void Grow(bool on)
    {
        Ui.Animate(_knobScale, ScaleTransform.ScaleXProperty, on ? 1.3 : 1, 200, Ui.Back);
        Ui.Animate(_knobScale, ScaleTransform.ScaleYProperty, on ? 1.3 : 1, 200, Ui.Back);
    }

    private void Move(Grid area, double x)
    {
        double usable = Math.Max(1, area.ActualWidth - 16);
        _value = Math.Clamp((x - 8) / usable * _max, 0, _max);
        if (_max > 100 && Math.Abs(_value - 100) < _max * 0.03) _value = 100; // sticks to 100 %
        Layout(area);
        Changed?.Invoke((int)Math.Round(_value));
    }

    private void Layout(Grid area)
    {
        double usable = Math.Max(0, area.ActualWidth - 16);
        double px = usable * _value / _max;
        _knobMove.X = px;
        _fill.Width = Math.Max(0, px);
        _label.Text = $"{Math.Round(_value)} %";
    }
}

/// <summary>Background themes as little window previews; the selection ring springs onto the chosen one.</summary>
public sealed class ThemePicker : WrapPanel
{
    private readonly List<(Border ring, ScaleTransform scale, string name)> _items = new();
    public event Action<string>? Picked;

    public ThemePicker(IEnumerable<Theme.ThemeOption> options, string selected)
    {
        foreach (var o in options)
        {
            // mini window: background, sidebar, two cards and an accent dot
            var bg = new SolidColorBrush(Theme.Parse(o.Bg));
            var surface = new SolidColorBrush(Theme.Parse(o.Surface));
            var surface2 = new SolidColorBrush(Theme.Parse(o.Surface3));
            var preview = new Grid { Width = 92, Height = 58 };
            preview.Children.Add(new Border { Background = bg, CornerRadius = new CornerRadius(9) });
            preview.Children.Add(new Border { Background = surface, CornerRadius = new CornerRadius(9, 0, 0, 9), Width = 24, HorizontalAlignment = HorizontalAlignment.Left });
            preview.Children.Add(new Border { Background = surface2, CornerRadius = new CornerRadius(4), Height = 14, Margin = new Thickness(32, 10, 10, 0), VerticalAlignment = VerticalAlignment.Top });
            preview.Children.Add(new Border { Background = surface, CornerRadius = new CornerRadius(4), Height = 16, Margin = new Thickness(32, 0, 10, 10), VerticalAlignment = VerticalAlignment.Bottom });
            preview.Children.Add(new Ellipse { Width = 8, Height = 8, Fill = Ui.Brush("Accent"), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(8, 9, 0, 0) });

            var ring = new Border
            {
                CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(2), BorderBrush = Ui.Brush("Accent"),
                Margin = new Thickness(-4), Opacity = 0, IsHitTestVisible = false,
            };
            var frame = new Grid();
            frame.Children.Add(new Border { CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Color.FromArgb(0x22, 255, 255, 255)), Child = preview });
            frame.Children.Add(ring);

            var scale = new ScaleTransform(1, 1);
            var label = new TextBlock { Text = Lang.T(o.Name), FontSize = 12.5, Foreground = Ui.Brush("SubText"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0) };
            var cell = new StackPanel
            {
                Margin = new Thickness(4, 4, 14, 4), Cursor = Cursors.Hand, Background = Brushes.Transparent, ToolTip = Lang.T(o.Hint),
                RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = scale,
            };
            cell.Children.Add(frame);
            cell.Children.Add(label);
            cell.MouseEnter += (_, _) => { Ui.Animate(scale, ScaleTransform.ScaleXProperty, 1.05, 180); Ui.Animate(scale, ScaleTransform.ScaleYProperty, 1.05, 180); };
            cell.MouseLeave += (_, _) => { Ui.Animate(scale, ScaleTransform.ScaleXProperty, 1, 220); Ui.Animate(scale, ScaleTransform.ScaleYProperty, 1, 220); };
            string name = o.Name;
            cell.MouseLeftButtonUp += (_, _) =>
            {
               
                if (Select(name)) Picked?.Invoke(name);
            };
            _items.Add((ring, scale, name));
            Children.Add(cell);
        }
        Select(selected, animate: false);
    }

    private string? _current;

    private bool Select(string name, bool animate = true)
    {
        if (_current == name) return false;
        _current = name;
        foreach (var (ring, _, n) in _items)
        {
            bool on = n == name;
            Ui.Animate(ring, OpacityProperty, on ? 1 : 0, animate ? 220 : 1);
            if (on && animate)
            {
                var st = new ScaleTransform(1, 1);
                ring.RenderTransformOrigin = new Point(0.5, 0.5);
                ring.RenderTransform = st;
                var ease = new ElasticEase { Oscillations = 1, Springiness = 5, EasingMode = EasingMode.EaseOut };
                Ui.Animate(st, ScaleTransform.ScaleXProperty, 1, 480, ease, 0, 1.12);
                Ui.Animate(st, ScaleTransform.ScaleYProperty, 1, 480, ease, 0, 1.12);
            }
        }
        return true;
    }
}
