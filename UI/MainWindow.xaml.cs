using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Clipr.UI;

public partial class MainWindow : Window
{
    private readonly ClipService _svc;
    private readonly RadioButton[] _nav;
    private HomePage? _home;
    private ClipsPage? _clips;
    private SettingsPage? _settings;
    private AboutPage? _about;
    private ClipsPage? _shots;
    private int _current = -1;
    private Storyboard? _chipPulse;

    private readonly System.Windows.Threading.DispatcherTimer _recTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    public int CurrentPage => Math.Max(0, _current);

    public MainWindow(ClipService svc, int startPage = 0)
    {
        _svc = svc;
        InitializeComponent();
        LogoHost.Content = Ui.Logo(26, animate: true);
        _recTimer.Tick += (_, _) => UpdateChip();
        _nav = new[] { NavHome, NavClips, NavShots, NavSettings, NavAbout };
        for (int i = 0; i < _nav.Length; i++)
        {
            int index = i;
            _nav[i].Checked += (_, _) => Navigate(index, fromUser: true);
            _nav[i].MouseEnter += (_, _) => ShowNavLabel(index);
            _nav[i].MouseLeave += (_, _) => HideNavLabel();
        }
        MinButton.Click += (_, _) => WindowState = WindowState.Minimized;
        MaxButton.Click += (_, _) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        StateChanged += (_, _) =>
        {
            bool max = WindowState == WindowState.Maximized;
            // a borderless maximized window spills a few pixels past the screen: keep content inside
            Root.Margin = max ? new Thickness(7) : new Thickness(0);
            MaxIcon.Data = Geometry.Parse(max ? "M2,0 L10,0 L10,8 M0,2 L8,2 L8,10 L0,10 Z" : "M0,0 L10,0 L10,10 L0,10 Z");
            MaxButton.ToolTip = max ? Lang.T("Restaurer") : Lang.T("Agrandir");
        };
        // icons as real geometries (a string in Tag is not converted by every binding)
        foreach (var nav in _nav)
        {
            if (nav.Tag is string data) nav.Tag = Geometry.Parse(data);
            if (nav.Content is string label) nav.Content = Lang.T(label);
        }
        MinButton.ToolTip = Lang.T("Réduire");
        CloseButton.ToolTip = Lang.T("Fermer");
        MaxButton.ToolTip = Lang.T("Agrandir");
        CloseButton.Click += (_, _) => Close();
        SourceInitialized += (_, _) => StyleWindowFrame();

        _svc.StateChanged += UpdateChip;
        _svc.RecordingChanged += UpdateChip;
        _svc.ClipSaved += OnClipSaved;
        _svc.ShotSaved += OnShotSaved;
        _svc.ErrorRaised += OnError;
        var app = (App)Application.Current;
        app.UpdateFound += ShowUpdateCard;
        Closed += (_, _) =>
        {
            app.UpdateFound -= ShowUpdateCard;
            _recTimer.Stop();
            _svc.StateChanged -= UpdateChip;
            _svc.RecordingChanged -= UpdateChip;
            _svc.ClipSaved -= OnClipSaved;
            _svc.ShotSaved -= OnShotSaved;
            _svc.ErrorRaised -= OnError;
            _home?.Detach();
            _clips?.Detach();
            _shots?.Detach();
            _settings?.Detach();
        };

        Root.Opacity = 0;
        Loaded += (_, _) =>
        {
            Ui.Animate(Root, OpacityProperty, 1, 300, Ui.Out, 0, 0);
            Navigate(startPage, fromUser: false);
            ShowUpdateCard();
            UpdateChip();
            // build the other pages while nothing happens, so the first visit is instant
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, () =>
            {
                _clips ??= new ClipsPage(_svc);
                _shots ??= new ClipsPage(_svc, shots: true);
                _settings ??= new SettingsPage(_svc);
                _about ??= new AboutPage(_svc);
            });
        };
    }

    private UpdateCard? _updateCard;

    private void ShowUpdateCard()
    {
        var r = ((App)Application.Current).PendingUpdate;
        if (r == null) return;
        FloatHost.Children.Clear();
        _updateCard = new UpdateCard(r, _svc) { Margin = new Thickness(0) };
        FloatHost.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(15),
            Background = Ui.Brush("Surface2"),
            Child = _updateCard,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 26, ShadowDepth = 6, Opacity = 0.5, Color = Colors.Black },
        });
    }

    public void ShowPage(int index) => _nav[index].IsChecked = true;

    private ClipPreview? _preview;
    private Rect _normalBounds;
    private WindowState _normalState;
    private bool _isFullscreen;

    /// <summary>Video full screen: the window covers the whole monitor (taskbar included), then comes back.</summary>
    public void SetFullscreen(bool on)
    {
        if (on == _isFullscreen) return;
        _isFullscreen = on;
        if (on)
        {
            _normalState = WindowState;
            _normalBounds = new Rect(Left, Top, Width, Height);
            if (WindowState != WindowState.Normal) WindowState = WindowState.Normal;
            var screen = System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(this).Handle).Bounds;
            var dpi = VisualTreeHelper.GetDpi(this);
            Topmost = true;
            Left = screen.Left / dpi.DpiScaleX;
            Top = screen.Top / dpi.DpiScaleY;
            Width = screen.Width / dpi.DpiScaleX;
            Height = screen.Height / dpi.DpiScaleY;
        }
        else
        {
            Topmost = false;
            Left = _normalBounds.Left; Top = _normalBounds.Top;
            Width = _normalBounds.Width; Height = _normalBounds.Height;
            WindowState = _normalState;
        }
    }

    /// <summary>Plays a clip inside Clipr (instead of the Windows player).</summary>
    public void OpenPreview(ClipItem item)
    {
        _preview?.Close();
        var p = new ClipPreview(item);
        _preview = p;
        p.Closed += () =>
        {
            OverlayHost.Children.Remove(p);
            if (_preview == p) _preview = null;
        };
        OverlayHost.Children.Add(p);
    }

    /// <summary>Asks before something is deleted. onYes runs only when the user confirms.</summary>
    public void Confirm(string title, string message, string confirmText, Action onYes)
    {
        var d = new ConfirmDialog(title, message, confirmText, onYes);
        d.Closed += () => OverlayHost.Children.Remove(d);
        OverlayHost.Children.Add(d);
    }

    /// <summary>Confirm from any element of the main window (runs directly elsewhere).</summary>
    public static void ConfirmFrom(DependencyObject source, string title, string message, string confirmText, Action onYes)
    {
        if (Window.GetWindow(source) is MainWindow mw) mw.Confirm(title, message, confirmText, onYes);
        else onYes();
    }

    private void Navigate(int index, bool fromUser)
    {
        if (index == _current) return;
        _current = index;
        _nav[index].IsChecked = true;

        // glide the selection pill
        double y = index * 56;
        Ui.Animate(PillMove, TranslateTransform.YProperty, y, 380, new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 });

        UIElement page = index switch
        {
            0 => _home ??= new HomePage(_svc, i => ShowPage(i)),
            1 => _clips ??= new ClipsPage(_svc),
            2 => _shots ??= new ClipsPage(_svc, shots: true),
            3 => _settings ??= new SettingsPage(_svc),
            _ => _about ??= new AboutPage(_svc),
        };
        _preview?.Close();
        PageHost.Content = page;
        PageHost.Opacity = 0;
        Ui.Animate(PageHost, OpacityProperty, 1, 240, Ui.Out, 0, 0);
        Ui.Animate(PageMove, TranslateTransform.YProperty, 0, 380, PageEase, 0, 14);
    }

    private void ShowNavLabel(int index)
    {
        NavLabelText.Text = _nav[index].Content as string ?? "";
        // align with the hovered icon
        // the label has a fixed height (30), so its middle is simply 15 px under its top
        var center = _nav[index].TranslatePoint(new Point(0, _nav[index].ActualHeight / 2), Root);
        NavLabel.Margin = new Thickness(-4, Math.Round(center.Y - 15), 0, 0);
        Ui.Animate(NavLabel, OpacityProperty, 1, 160, Ui.Out, 0);
        Ui.Animate(NavLabelMove, TranslateTransform.XProperty, 0, 300, Ui.Back);
    }

    private void HideNavLabel()
    {
        Ui.Animate(NavLabel, OpacityProperty, 0, 140, Ui.Out);
        Ui.Animate(NavLabelMove, TranslateTransform.XProperty, -10, 200, Ui.Out);
    }

    private static readonly IEasingFunction PageEase = new QuinticEase { EasingMode = EasingMode.EaseOut };

    private void UpdateChip()
    {
        if (_svc.IsRecording || _svc.IsFinishingRecording)
        {
            if (!_recTimer.IsEnabled) _recTimer.Start();
            ChipText.Text = _svc.IsFinishingRecording ? "…" : Ui.FormatElapsed(_svc.RecordingElapsed);
            ChipText.Visibility = Visibility.Visible;
            StatusChip.ToolTip = _svc.IsFinishingRecording ? Lang.T("Finalisation de l'enregistrement…") : "Enregistrement en cours";
            ChipText.Foreground = Ui.Brush("Text");
            ChipDot.Fill = Ui.Brush("Rec");
            StartChipPulse();
            return;
        }
        _recTimer.Stop();
        ChipText.Foreground = Ui.Brush("SubText");
        (string text, string brush, bool pulse) = _svc.State switch
        {
            CaptureState.Recording => (Lang.T("Capture en continu"), "Accent", true),
            CaptureState.Paused => ("En pause", "SubText", false),
            CaptureState.Error => (Lang.T("Capture arrêtée"), "Accent", false),
            CaptureState.Downloading => (Lang.T("Téléchargement…"), "SubText", true),
            CaptureState.Detecting => (Lang.T("Détection…"), "SubText", true),
            _ => (Lang.T("Démarrage…"), "SubText", true),
        };
        ChipText.Visibility = Visibility.Collapsed;
        StatusChip.ToolTip = text;
        ChipDot.Fill = Ui.Brush(brush);
        if (pulse) StartChipPulse();
        else if (_chipPulse != null)
        {
            _chipPulse.Stop(this);
            _chipPulse = null;
            ChipDot.Opacity = 1;
        }
    }

    private void StartChipPulse()
    {
        if (_chipPulse == null && Ui.AnimationsEnabled)
        {
            _chipPulse = new Storyboard { RepeatBehavior = RepeatBehavior.Forever, AutoReverse = true };
            var a = new DoubleAnimation(1, 0.25, TimeSpan.FromSeconds(0.9)) { EasingFunction = new SineEase() };
            Storyboard.SetTarget(a, ChipDot);
            Storyboard.SetTargetProperty(a, new PropertyPath(OpacityProperty));
            _chipPulse.Children.Add(a);
            _chipPulse.Begin(this, true);
        }
    }

    private void OnClipSaved(string path, bool recording) =>
        ShowToast((recording ? Lang.T("Enregistrement sauvegardé") : Lang.T("Clip sauvegardé")) + " · " + System.IO.Path.GetFileNameWithoutExtension(path), true);

    private void OnShotSaved(string path) => ShowToast(Lang.T("Capture d'écran sauvegardée"), true);

    private void OnError(string msg) => ShowToast(msg, false);

    public void ShowToast(string text, bool success)
    {
        ToastText.Text = text;
        ToastDot.Fill = success ? Ui.Brush("Green") : Ui.Brush("Accent");
        ToastIcon.Data = Geometry.Parse(success ? "M6,11.5 L9.5,15 L16,8" : "M11,6 L11,12 M11,15.5 L11,15.6");
        var fade = new DoubleAnimationUsingKeyFrames();
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        fade.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(200))));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(2800))));
        fade.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(3100))));
        Toast.BeginAnimation(OpacityProperty, fade);
        Ui.Animate(ToastMove, TranslateTransform.YProperty, 0, 420, Ui.Back, 0, 30);
    }

    // ---- Native frame: rounded corners + dark caption on Windows 11 ----
    private void StyleWindowFrame()
    {
        var h = new WindowInteropHelper(this).Handle;
        int dark = 1, round = 2;
        DwmSetWindowAttribute(h, 20, ref dark, sizeof(int));   // DWMWA_USE_IMMERSIVE_DARK_MODE
        DwmSetWindowAttribute(h, 33, ref round, sizeof(int));  // DWMWA_WINDOW_CORNER_PREFERENCE = ROUND
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
}
