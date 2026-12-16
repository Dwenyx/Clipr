using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace Clipr.UI;

/// <summary>
/// Opening screen: the white mark alone in the middle of the screen (no tile, no ring),
/// its rounded arc turning around the dot while Clipr loads.
/// </summary>
public sealed class SplashWindow : Window
{
    private readonly Grid _root = new();
    private readonly Stopwatch _shown = new();
    private bool _finishing;

    public SplashWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        Width = 220; Height = 220;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/Assets/Clipr.ico"));

        var logo = Ui.Logo(96, animate: true, spin: true);
        // a soft shadow keeps the white mark readable on a light wallpaper
        logo.Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 0, Opacity = 0.55, Color = Colors.Black };
        _root.Children.Add(logo);
        _root.RenderTransformOrigin = new Point(0.5, 0.5);
        var scale = new ScaleTransform(0.85, 0.85);
        _root.RenderTransform = scale;
        Content = _root;
        _root.Opacity = 0;

        Loaded += (_, _) =>
        {
            var spring = new ElasticEase { Oscillations = 1, Springiness = 5, EasingMode = EasingMode.EaseOut };
            Ui.Animate(_root, OpacityProperty, 1, 200, Ui.Out, 0, 0);
            Ui.Animate(scale, ScaleTransform.ScaleXProperty, 1, 650, spring, 0, 0.85);
            Ui.Animate(scale, ScaleTransform.ScaleYProperty, 1, 650, spring, 0, 0.85);
        };
    }

    /// <summary>Shows the splash right away. Call Finish when the app is ready.</summary>
    public static SplashWindow Begin()
    {
        var s = new SplashWindow();
        s.Show();
        s._shown.Start();
        return s;
    }

    /// <summary>Waits until the splash was visible at least minimumMs, runs next(), then fades out.</summary>
    public void Finish(Action? next = null, int minimumMs = 1100)
    {
        if (_finishing) return;
        _finishing = true;
        int wait = (int)Math.Max(1, minimumMs - _shown.ElapsedMilliseconds);
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(wait) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            try { next?.Invoke(); }
            catch (Exception ex) { Log.Write("After splash: " + ex); }
            var st = (ScaleTransform)_root.RenderTransform;
            Ui.Animate(st, ScaleTransform.ScaleXProperty, 1.15, 260);
            Ui.Animate(st, ScaleTransform.ScaleYProperty, 1.15, 260);
            Ui.Animate(_root, OpacityProperty, 0, 260, done: Close);
        };
        timer.Start();
    }

    public static void Run(Action next, int minimumMs = 1100) => Begin().Finish(next, minimumMs);
}
