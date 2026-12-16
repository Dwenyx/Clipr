using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;
using WpfApp = System.Windows.Application;

namespace Clipr.UI;

/// <summary>Small helpers to build the UI in code and animate it.</summary>
public static class Ui
{
    public static Brush Brush(string key) => (Brush)WpfApp.Current.Resources[key];
    public static Color Color(string key) => (Color)WpfApp.Current.Resources[key];
    public static Style Style(string key) => (Style)WpfApp.Current.Resources[key];

    public static TextBlock Text(string text, string style = "Body", double? size = null)
    {
        var t = new TextBlock { Text = text, Style = Style(style) };
        if (size != null) t.FontSize = size.Value;
        return t;
    }

    public static Path Icon(string data, double size = 18, Brush? stroke = null, double thickness = 1.8) => new()
    {
        Data = Geometry.Parse(data),
        Width = size,
        Height = size,
        Stretch = Stretch.Uniform,
        Stroke = stroke ?? Brush("Text"),
        StrokeThickness = thickness,
        StrokeStartLineCap = PenLineCap.Round,
        StrokeEndLineCap = PenLineCap.Round,
        StrokeLineJoin = PenLineJoin.Round,
    };

    public static Button Button(string text, string style, Action onClick, string? icon = null)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        if (icon != null)
            content.Children.Add(new ContentControl { Content = Icon(icon, 15, style == "PrimaryButton" ? Brush("OnAccent") : Brush("Text")), Margin = new Thickness(0, 0, 8, 0), Focusable = false });
        content.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        var b = new Button { Content = content, Style = Style(style) };
        b.Click += (_, _) => { Sounds.Play(Sfx.Click); onClick(); };
        return b;
    }

    /// <summary>
    /// Round icon button; on hover its name slides out next to the icon (no text by default, so headers stay tidy).
    /// </summary>
    public static Border IconButton(string icon, string label, Action onClick, string colorKey = "Text")
    {
        var color = Brush(colorKey);
        var text = new TextBlock
        {
            Text = label, Foreground = color, FontSize = 13, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 2, 0), Opacity = 0, MaxWidth = 0, TextWrapping = TextWrapping.NoWrap,
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(Icon(icon, 17, color, 1.8));
        row.Children.Add(text);
        var hover = new Border { CornerRadius = new CornerRadius(12), Background = Brushes.White, Opacity = 0 };
        var g = new Grid();
        g.Children.Add(new Border { CornerRadius = new CornerRadius(12), Background = Brush("Surface2") });
        g.Children.Add(hover);
        g.Children.Add(new Border { Padding = new Thickness(11, 10, 11, 10), Child = row });
        var b = new Border { Child = g, Cursor = System.Windows.Input.Cursors.Hand, Background = Brushes.Transparent, VerticalAlignment = VerticalAlignment.Center, ToolTip = label };
        b.MouseEnter += (_, _) =>
        {
            Animate(hover, UIElement.OpacityProperty, 0.07, 150);
            Animate(text, FrameworkElement.MaxWidthProperty, 180, 320, Out);
            Animate(text, UIElement.OpacityProperty, 1, 220, Out, 60);
        };
        b.MouseLeave += (_, _) =>
        {
            Animate(hover, UIElement.OpacityProperty, 0, 220);
            Animate(text, FrameworkElement.MaxWidthProperty, 0, 260, Out);
            Animate(text, UIElement.OpacityProperty, 0, 140);
        };
        b.MouseLeftButtonUp += (_, e) => { e.Handled = true; Sounds.Play(Sfx.Click); Pop(b, 0.92); onClick(); };
        return b;
    }

    public static readonly IEasingFunction Out = new CubicEase { EasingMode = EasingMode.EaseOut };
    public static readonly IEasingFunction Back = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 };

    /// <summary>Settings → Apparence → Animations. When off, everything jumps to its end state.</summary>
    public static bool AnimationsEnabled { get; set; } = true;

    public static void Animate(IAnimatable target, DependencyProperty prop, double to, double ms,
        IEasingFunction? ease = null, double delayMs = 0, double? from = null, Action? done = null)
    {
        if (!AnimationsEnabled) { ms = 1; delayMs = 0; }
        var a = new DoubleAnimation
        {
            To = to,
            Duration = TimeSpan.FromMilliseconds(ms),
            EasingFunction = ease ?? Out,
            BeginTime = TimeSpan.FromMilliseconds(delayMs),
        };
        if (from != null) a.From = from;
        if (done != null) a.Completed += (_, _) => done();
        target.BeginAnimation(prop, a);
    }

    /// <summary>Fade + slide up entrance.</summary>
    public static void Enter(FrameworkElement el, double delayMs = 0, double dy = 14, double ms = 320)
    {
        var tt = new TranslateTransform(0, dy);
        el.RenderTransform = tt;
        el.Opacity = 0;
        Animate(el, UIElement.OpacityProperty, 1, ms, Out, delayMs, 0);
        Animate(tt, TranslateTransform.YProperty, 0, ms, Out, delayMs, dy);
    }

    /// <summary>Little "pop" for feedback.</summary>
    public static void Pop(FrameworkElement el, double scale = 1.12)
    {
        var st = new ScaleTransform(1, 1);
        el.RenderTransformOrigin = new Point(0.5, 0.5);
        el.RenderTransform = st;
        var ease = new ElasticEase { Oscillations = 1, Springiness = 5, EasingMode = EasingMode.EaseOut };
        Animate(st, ScaleTransform.ScaleXProperty, 1, 500, ease, 0, scale);
        Animate(st, ScaleTransform.ScaleYProperty, 1, 500, ease, 0, scale);
    }

    public static Border Card(UIElement child, Thickness? padding = null) => new()
    {
        Style = Style("Card"),
        Padding = padding ?? new Thickness(22),
        Child = child,
    };

    public static string HotkeyText(Settings s) => Settings.HotkeyToText(s.Hotkey);
    public static string RecordHotkeyText(Settings s) => Settings.HotkeyToText(s.RecordHotkey);

    // ---------------- Logo ----------------
    // Original mark: a thick open "C" (clip) around a dot (record). White on black.
    private const string LogoArc = "M17.85,13.03 A5.94,5.94 0 1 1 14.97,6.86";

    /// <summary>
    /// The Clipr mark: white, no tile. animate = the arc draws itself and the dot pops in;
    /// spin = the arc keeps turning around the dot (loading indicator).
    /// </summary>
    public static FrameworkElement Logo(double size, bool background = false, bool animate = false, Brush? markBrush = null, bool spin = false)
    {
        var mark = markBrush ?? Brushes.White;
        var canvas = new Canvas { Width = 24, Height = 24, UseLayoutRounding = false };
        var arc = new Path
        {
            Data = Geometry.Parse(LogoArc), Stroke = mark, StrokeThickness = 2.52,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
        };
        // The dot is a geometry (not a positioned element) so layout rounding can't nudge it off-center
        var dot = new Path { Data = new EllipseGeometry(new Point(12, 12), 2.28, 2.28), Fill = mark };
        canvas.Children.Add(arc);
        canvas.Children.Add(dot);

        var grid = new Grid { Width = size, Height = size };
        if (background)
            grid.Children.Add(new Border { Background = Brushes.Black, CornerRadius = new CornerRadius(size * 0.225) });
        grid.Children.Add(new Viewbox { Child = canvas, UseLayoutRounding = false, Margin = new Thickness(background ? 0 : -size * 0.18) });

        if (spin)
        {
            var rot = new RotateTransform(0, 12, 12); // around the dot
            arc.RenderTransform = rot;
            rot.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.1))
            {
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            });
        }
        if (animate && AnimationsEnabled)
        {
            arc.StrokeDashArray = new DoubleCollection { 12.5, 12.5 };
            arc.StrokeDashOffset = 12.5;
            Animate(arc, Shape.StrokeDashOffsetProperty, 0, 650, new CubicEase { EasingMode = EasingMode.EaseInOut }, 60, 12.5);
            var st = new ScaleTransform(0, 0, 12, 12); // scale around the logo center
            dot.RenderTransform = st;
            var ease = new ElasticEase { Oscillations = 1, Springiness = 4, EasingMode = EasingMode.EaseOut };
            Animate(st, ScaleTransform.ScaleXProperty, 1, 600, ease, 250, 0);
            Animate(st, ScaleTransform.ScaleYProperty, 1, 600, ease, 250, 0);
        }
        return grid;
    }

    public static string FormatElapsed(TimeSpan t) =>
        t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"mm\:ss");
}
