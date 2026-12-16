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
            var cell = new Grid { Width = 34, Height = 34, Margin = new Thickness(0, 0, 6, 0), Cursor = Cursors.Hand, Background = Brushes.Transparent, ToolTip = o.Name };
            cell.Children.Add(ring);
            cell.Children.Add(dot);
            cell.MouseEnter += (_, _) => { Ui.Animate(dotScale, ScaleTransform.ScaleXProperty, 1.15, 180); Ui.Animate(dotScale, ScaleTransform.ScaleYProperty, 1.15, 180); };
            cell.MouseLeave += (_, _) => { Ui.Animate(dotScale, ScaleTransform.ScaleXProperty, 1, 220); Ui.Animate(dotScale, ScaleTransform.ScaleYProperty, 1, 220); };
            string hex = o.Hex;
            cell.MouseLeftButtonUp += (_, _) => { Sounds.Play(Sfx.Click); Select(hex); Picked?.Invoke(hex); };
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
    private double _value; // 0..100
    private bool _dragging;

    public event Action<int>? Changed;   // while dragging
    public event Action<int>? Committed; // on release

    public VolumeSlider(int value)
    {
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

        _value = Math.Clamp(value, 0, 100);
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
        _value = Math.Clamp((x - 8) / usable * 100, 0, 100);
        Layout(area);
        Changed?.Invoke((int)Math.Round(_value));
    }

    private void Layout(Grid area)
    {
        double usable = Math.Max(0, area.ActualWidth - 16);
        double px = usable * _value / 100;
        _knobMove.X = px;
        _fill.Width = Math.Max(0, px);
        _label.Text = $"{Math.Round(_value)} %";
    }
}
