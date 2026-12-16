using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using Path = System.Windows.Shapes.Path;

namespace Clipr.UI;

/// <summary>
/// Opening screen. While Clipr loads, the white mark sits alone in the middle of the screen and its
/// rounded arc turns around the dot. Once ready, the arc settles into a "C", the letters "lıpr" slide
/// out next to it and the dot hops onto the i: the logo writes "Clipr".
/// </summary>
public sealed class SplashWindow : Window
{
    private const string LogoArc = "M17.85,13.03 A5.94,5.94 0 1 1 14.97,6.86";
    private const double W = 480, H = 220;
    private const double K = 4.4;                 // logo units → pixels
    private const double WordSize = 92;

    private readonly Canvas _group = new() { Width = W, Height = H };
    private readonly TranslateTransform _groupMove = new();
    private readonly ScaleTransform _groupScale = new(0.85, 0.85, W / 2, H / 2);
    private readonly RotateTransform _spin = new(0);
    private readonly Path _dot;
    private readonly TranslateTransform _dotMove;
    private readonly ScaleTransform _dotScale = new(1, 1);
    private readonly List<(Path letter, TranslateTransform move)> _letters = new();
    private readonly double _shift;
    private readonly Point _dotTarget;
    private readonly double _dotTargetScale;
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
        Width = W; Height = H;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/Assets/Clipr.ico"));

        double cx = W / 2, cy = H / 2;
        double radius = 7.2 * K; // arc radius + half stroke, in pixels

        // ---- the "C": arc geometry centered on (0,0), placed at the center ----
        var arcGeo = Geometry.Parse(LogoArc).Clone();
        var gt = new TransformGroup();
        gt.Children.Add(new TranslateTransform(-12, -12));
        gt.Children.Add(new ScaleTransform(K, K));
        arcGeo.Transform = gt;
        var arc = new Path
        {
            Data = arcGeo, Stroke = Brushes.White, StrokeThickness = 2.52 * K,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, RenderTransform = _spin,
        };
        Canvas.SetLeft(arc, cx);
        Canvas.SetTop(arc, cy);
        _group.Children.Add(arc);

        // ---- the letters after the C, on the C's baseline ----
        var face = new Typeface(new FontFamily("Segoe UI Variable Display, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        double dpi = 1.0;
        try { dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip; } catch { }
        FormattedText Text(string t) => new(t, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, WordSize, Brushes.White, dpi);
        const string word = "lıpr"; // dotless i: the logo's dot becomes its dot
        var full = Text(word);
        double baseline = cy + radius * 0.98;
        double top = baseline - full.Baseline;
        double x0 = cx + radius + WordSize * 0.03;
        Rect iBounds = Rect.Empty;
        for (int i = 0; i < word.Length; i++)
        {
            double x = x0 + (i == 0 ? 0 : Text(word[..i]).WidthIncludingTrailingWhitespace);
            var geo = Text(word[i].ToString()).BuildGeometry(new Point(x, top));
            if (word[i] == 'ı') iBounds = geo.Bounds;
            var move = new TranslateTransform(-16, 0);
            var letter = new Path { Data = geo, Fill = Brushes.White, Opacity = 0, RenderTransform = move };
            _group.Children.Add(letter);
            _letters.Add((letter, move));
        }
        double right = x0 + full.WidthIncludingTrailingWhitespace;
        // center the whole word once it is written
        _shift = W / 2 - ((cx - radius) + right) / 2;

        // ---- the dot: starts in the middle of the C, ends on the i ----
        double r = 2.28 * K;
        _dot = new Path { Data = new EllipseGeometry(new Point(0, 0), r, r), Fill = Brushes.White };
        _dotMove = new TranslateTransform(cx, cy);
        var dg = new TransformGroup();
        dg.Children.Add(_dotScale);
        dg.Children.Add(_dotMove);
        _dot.RenderTransform = dg;
        _group.Children.Add(_dot);
        if (iBounds.IsEmpty) iBounds = new Rect(x0 + WordSize * 0.3, baseline - WordSize * 0.5, WordSize * 0.1, WordSize * 0.5);
        double dotR = Math.Max(4, iBounds.Width * 0.62);
        _dotTargetScale = dotR / r;
        _dotTarget = new Point(iBounds.Left + iBounds.Width / 2, iBounds.Top - WordSize * 0.09 - dotR);

        var groupTransforms = new TransformGroup();
        groupTransforms.Children.Add(_groupScale);
        groupTransforms.Children.Add(_groupMove);
        _group.RenderTransform = groupTransforms;
        // a soft shadow keeps the white mark readable on a light wallpaper
        _group.Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 0, Opacity = 0.55, Color = Colors.Black };
        _group.Opacity = 0;
        Content = _group;

        Loaded += (_, _) =>
        {
            var spring = new ElasticEase { Oscillations = 1, Springiness = 5, EasingMode = EasingMode.EaseOut };
            Ui.Animate(_group, OpacityProperty, 1, 200, Ui.Out, 0, 0);
            Ui.Animate(_groupScale, ScaleTransform.ScaleXProperty, 1, 650, spring, 0, 0.85);
            Ui.Animate(_groupScale, ScaleTransform.ScaleYProperty, 1, 650, spring, 0, 0.85);
            // loading: the arc turns around the dot
            _spin.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.1))
            {
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            });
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

    /// <summary>
    /// Waits until the loader turned at least minimumMs, writes "Clipr", runs next() (the main window appears)
    /// and fades out.
    /// </summary>
    public void Finish(Action? next = null, int minimumMs = 900)
    {
        if (_finishing) return;
        _finishing = true;
        int wait = (int)Math.Max(1, minimumMs - _shown.ElapsedMilliseconds);
        After(wait, () =>
        {
            if (!Ui.AnimationsEnabled) { RunSafely(next); Close(); return; }
            Write();
            After(1500, () =>
            {
                RunSafely(next);
                Ui.Animate(_group, OpacityProperty, 0, 320, Ui.Out, 120, done: Close);
            });
        });
    }

    /// <summary>The arc settles, the word slides out, the dot hops onto the i.</summary>
    private void Write()
    {
        // stop spinning on a full turn so the C faces the right way
        double angle = _spin.Angle;
        double rest = Math.Ceiling((angle + 60) / 360) * 360;
        _spin.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(angle, rest, TimeSpan.FromMilliseconds(520))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        });

        var glide = new QuinticEase { EasingMode = EasingMode.EaseInOut };
        Ui.Animate(_groupMove, TranslateTransform.XProperty, _shift, 620, glide, 300);
        for (int i = 0; i < _letters.Count; i++)
        {
            var (letter, move) = _letters[i];
            Ui.Animate(letter, OpacityProperty, 1, 260, Ui.Out, 420 + i * 65);
            Ui.Animate(move, TranslateTransform.XProperty, 0, 420, new BackEase { Amplitude = 0.4, EasingMode = EasingMode.EaseOut }, 420 + i * 65);
        }

        // the hop: across in a smooth curve, up then down onto the i
        const int hopStart = 640, hopMs = 560;
        Ui.Animate(_dotMove, TranslateTransform.XProperty, _dotTarget.X, hopMs, new SineEase { EasingMode = EasingMode.EaseInOut }, hopStart);
        var y = new DoubleAnimationUsingKeyFrames { BeginTime = TimeSpan.FromMilliseconds(hopStart) };
        double peak = Math.Min(_dotTarget.Y, H / 2) - 46;
        y.KeyFrames.Add(new EasingDoubleKeyFrame(peak, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(hopMs * 0.45)), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
        y.KeyFrames.Add(new EasingDoubleKeyFrame(_dotTarget.Y, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(hopMs)), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
        _dotMove.BeginAnimation(TranslateTransform.YProperty, y);
        Ui.Animate(_dotScale, ScaleTransform.ScaleXProperty, _dotTargetScale, hopMs, Ui.Out, hopStart);
        Ui.Animate(_dotScale, ScaleTransform.ScaleYProperty, _dotTargetScale, hopMs, Ui.Out, hopStart);
        // landing squash
        After(hopStart + hopMs, () =>
        {
            var land = new ElasticEase { Oscillations = 1, Springiness = 4, EasingMode = EasingMode.EaseOut };
            Ui.Animate(_dotScale, ScaleTransform.ScaleXProperty, _dotTargetScale, 420, land, 0, _dotTargetScale * 1.35);
            Ui.Animate(_dotScale, ScaleTransform.ScaleYProperty, _dotTargetScale, 420, land, 0, _dotTargetScale * 0.7);
        });
    }

    private static void RunSafely(Action? next)
    {
        try { next?.Invoke(); }
        catch (Exception ex) { Log.Write("After splash: " + ex); }
    }

    private static void After(int ms, Action a)
    {
        var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Math.Max(1, ms)) };
        t.Tick += (_, _) => { t.Stop(); a(); };
        t.Start();
    }

    public static void Run(Action next, int minimumMs = 900) => Begin().Finish(next, minimumMs);
}
