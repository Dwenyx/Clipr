using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace Clipr.UI;

/// <summary>Opening screen: the logo draws itself in the middle of the screen, then hands over.</summary>
public sealed class SplashWindow : Window
{
    private readonly Grid _root = new();

    public SplashWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        Width = 300; Height = 300;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/Assets/Clipr.ico"));

        // soft accent glow behind the tile
        var glow = new Ellipse
        {
            Width = 170, Height = 170, Fill = Ui.Brush("Accent"), Opacity = 0,
            Effect = new BlurEffect { Radius = 70 },
        };
        // loading ring orbiting the logo
        var ring = new Path
        {
            Data = Geometry.Parse("M90,8 A82,82 0 0 1 172,90"), Width = 180, Height = 180, Stretch = Stretch.None,
            Stroke = Ui.Brush("Accent"), StrokeThickness = 3, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new RotateTransform(), Opacity = 0,
        };
        var logo = Ui.Logo(120, background: true, animate: true);
        var scale = new ScaleTransform(0.82, 0.82);
        logo.RenderTransformOrigin = new Point(0.5, 0.5);
        logo.RenderTransform = scale;

        _root.Children.Add(glow);
        _root.Children.Add(ring);
        _root.Children.Add(logo);
        Content = _root;
        _root.Opacity = 0;

        Loaded += (_, _) =>
        {
            var spring = new ElasticEase { Oscillations = 1, Springiness = 5, EasingMode = EasingMode.EaseOut };
            Ui.Animate(_root, OpacityProperty, 1, 220, Ui.Out, 0, 0);
            Ui.Animate(scale, ScaleTransform.ScaleXProperty, 1, 700, spring, 0, 0.82);
            Ui.Animate(scale, ScaleTransform.ScaleYProperty, 1, 700, spring, 0, 0.82);
            Ui.Animate(glow, OpacityProperty, 0.35, 900, Ui.Out, 300, 0);
            Ui.Animate(ring, OpacityProperty, 1, 300, Ui.Out, 500, 0);
            ((RotateTransform)ring.RenderTransform).BeginAnimation(RotateTransform.AngleProperty,
                new DoubleAnimation(0, 360, TimeSpan.FromSeconds(0.9)) { RepeatBehavior = RepeatBehavior.Forever });
        };
    }

    /// <summary>Shows the splash, waits for the animation, runs next(), then fades out.</summary>
    public static void Run(Action next, int minimumMs = 1500)
    {
        if (!Ui.AnimationsEnabled) { next(); return; }
        var splash = new SplashWindow();
        splash.Show();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(minimumMs) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            next();
            var st = new ScaleTransform(1, 1);
            splash._root.RenderTransformOrigin = new Point(0.5, 0.5);
            splash._root.RenderTransform = st;
            Ui.Animate(st, ScaleTransform.ScaleXProperty, 1.12, 280);
            Ui.Animate(st, ScaleTransform.ScaleYProperty, 1.12, 280);
            Ui.Animate(splash._root, OpacityProperty, 0, 280, done: splash.Close);
        };
        timer.Start();
    }
}
