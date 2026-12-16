using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace Clipr.UI;

/// <summary>Home: big live indicator, one button to save, a few facts, latest clips.</summary>
public sealed class HomePage : UserControl
{
    private const string CheckIcon = "M6,12.5 L10,16.5 L18,8";
    private const string DotIcon = "M12,8 A4,4 0 1 1 11.99,8 Z";
    private const string StopIcon = "M8.5,8.5 L15.5,8.5 L15.5,15.5 L8.5,15.5 Z";
    private const string RecIcon = "M12,7 A5,5 0 1 1 11.99,7 Z";

    private readonly ClipService _svc;
    private readonly Action<int> _navigate;
    private readonly TextBlock _title = Ui.Text("", "H1");
    private readonly TextBlock _subtitle = Ui.Text("", "Sub", 14);
    private readonly Ellipse _ring1 = Ring(), _ring2 = Ring(), _burst = Ring();
    private readonly Ellipse _core = new() { Width = 92, Height = 92 };
    private readonly Path _coreIcon = new()
    {
        Width = 34, Height = 34, Stretch = Stretch.Uniform, Stroke = Brushes.White, Fill = Brushes.White,
        StrokeThickness = 3, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
    };
    private readonly Grid _coreGroup = new() { Width = 92, Height = 92 };
    private readonly Button _saveButton, _pauseButton, _recButton;
    private readonly TextBlock _pauseLabel, _recLabel;
    private readonly System.Windows.Shapes.Path _recButtonIcon;
    private readonly System.Windows.Threading.DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private bool _wasRecording;
    private readonly ProgressBar _progress = new() { Height = 4, Maximum = 1, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 14, 0, 0), BorderThickness = new Thickness(0) };
    private readonly UniformGrid _facts = new() { Rows = 1, Columns = 3 };
    private readonly StackPanel _recent = new() { Orientation = Orientation.Horizontal };
    private readonly StackPanel _recentSection = new();
    private Storyboard? _pulse;

    public HomePage(ClipService svc, Action<int> navigate)
    {
        _svc = svc;
        _navigate = navigate;

        // ---- Live indicator ----
        var indicator = new Grid { Width = 180, Height = 180 };
        indicator.Children.Add(_ring1);
        indicator.Children.Add(_ring2);
        indicator.Children.Add(_burst);
        _coreGroup.Children.Add(_core);
        _coreGroup.Children.Add(_coreIcon);
        indicator.Children.Add(_coreGroup);
        _core.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 30, ShadowDepth = 0, Opacity = 0.55, Color = Ui.Color("AccentColor") };

        _saveButton = Ui.Button("Sauver un clip", "PrimaryButton", () => _svc.SaveClip(), "M12,4 L12,15 M7,10.5 L12,15.5 L17,10.5 M5,20 L19,20");
        _recButton = Ui.Button("Enregistrer", "GhostButton", () => _svc.ToggleRecording(), RecIcon);
        _recLabel = (TextBlock)((StackPanel)_recButton.Content).Children[^1];
        _recButtonIcon = (System.Windows.Shapes.Path)((ContentControl)((StackPanel)_recButton.Content).Children[0]).Content;
        _recButtonIcon.Fill = Ui.Brush("Rec");
        _recButtonIcon.Stroke = Ui.Brush("Rec");
        _recButton.Margin = new Thickness(10, 0, 0, 0);
        _recButton.Padding = new Thickness(18, 11, 18, 11);

        _pauseButton = Ui.Button("Pause", "GhostButton", () => _svc.SetPaused(_svc.State != CaptureState.Paused));
        _pauseLabel = (TextBlock)((StackPanel)_pauseButton.Content).Children[^1];
        _pauseButton.Margin = new Thickness(10, 0, 0, 0);
        _pauseButton.Padding = new Thickness(18, 11, 18, 11);

        var buttons = new WrapPanel { Margin = new Thickness(0, 22, 0, 0) };
        buttons.Children.Add(_saveButton);
        buttons.Children.Add(_recButton);
        buttons.Children.Add(_pauseButton);

        var heroText = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(26, 0, 0, 0) };
        heroText.Children.Add(_title);
        _subtitle.Margin = new Thickness(0, 8, 0, 0);
        _subtitle.MaxWidth = 420;
        _subtitle.HorizontalAlignment = HorizontalAlignment.Left;
        heroText.Children.Add(_subtitle);
        _progress.Foreground = Ui.Brush("Accent");
        _progress.Background = Ui.Brush("Surface3");
        heroText.Children.Add(_progress);
        heroText.Children.Add(buttons);

        var heroGrid = new Grid();
        heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        heroGrid.ColumnDefinitions.Add(new ColumnDefinition());
        heroGrid.Children.Add(indicator);
        Grid.SetColumn(heroText, 1);
        heroGrid.Children.Add(heroText);
        var hero = Ui.Card(heroGrid, new Thickness(26, 22, 26, 22));

        // ---- Facts ----
        _facts.Margin = new Thickness(-6, 16, -6, 0);

        // ---- Recent clips ----
        var recentHeader = new DockPanel { Margin = new Thickness(0, 26, 0, 0) };
        var seeAll = new TextBlock { Text = "Tout voir  →", Foreground = Ui.Brush("SubText"), FontSize = 13, Cursor = System.Windows.Input.Cursors.Hand };
        seeAll.MouseEnter += (_, _) => seeAll.Foreground = Ui.Brush("Text");
        seeAll.MouseLeave += (_, _) => seeAll.Foreground = Ui.Brush("SubText");
        seeAll.MouseLeftButtonUp += (_, _) => { Sounds.Play(Sfx.Click); _navigate(1); };
        DockPanel.SetDock(seeAll, Dock.Right);
        recentHeader.Children.Add(seeAll);
        var h2 = Ui.Text("DERNIERS CLIPS", "H2");
        h2.Margin = new Thickness(4, 0, 0, 0);
        recentHeader.Children.Add(h2);
        _recentSection.Children.Add(recentHeader);
        _recent.Margin = new Thickness(0, 12, 0, 0);
        _recentSection.Children.Add(_recent);

        var root = new StackPanel();
        root.Children.Add(hero);
        root.Children.Add(_facts);
        root.Children.Add(_recentSection);
        Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };

        Ui.Enter(hero, 0);
        Ui.Enter(_facts, 70);
        Ui.Enter(_recentSection, 140);

        _svc.StateChanged += Refresh;
        _svc.RecordingChanged += Refresh;
        _svc.SaveStarted += OnSaveStarted;
        _svc.ClipSaved += OnSaved;
        _tick.Tick += (_, _) => UpdateTimer();
        Unloaded += (_, _) => { StopPulse(); _tick.Stop(); };
        Loaded += (_, _) => { Refresh(); LoadRecent(); };
    }

    public void Detach()
    {
        _svc.StateChanged -= Refresh;
        _svc.RecordingChanged -= Refresh;
        _svc.SaveStarted -= OnSaveStarted;
        _svc.ClipSaved -= OnSaved;
        _tick.Stop();
    }

    private void UpdateTimer()
    {
        if (!_svc.IsRecording) { _tick.Stop(); return; }
        _title.Text = Ui.FormatElapsed(_svc.RecordingElapsed);
    }

    private static Ellipse Ring() => new()
    {
        Width = 92, Height = 92, StrokeThickness = 2, Opacity = 0,
        RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform(1, 1),
    };

    private void Refresh()
    {
        var s = _svc.Settings;
        string hk = Ui.HotkeyText(s);
        bool rec = _svc.State == CaptureState.Recording;
        string clipLen = s.ClipSeconds < 60 ? $"{s.ClipSeconds} dernières secondes" : $"{s.ClipSeconds / 60} dernière{(s.ClipSeconds >= 120 ? "s" : "")} minute{(s.ClipSeconds >= 120 ? "s" : "")}";

        bool recFree = _svc.IsRecording || _svc.IsFinishingRecording;
        (_title.Text, _subtitle.Text) = recFree
            ? (_svc.IsFinishingRecording ? "Finalisation…" : Ui.FormatElapsed(_svc.RecordingElapsed),
               _svc.IsFinishingRecording ? "Ton enregistrement est en train d'être sauvegardé." : $"Enregistrement en cours. {Ui.RecordHotkeyText(s)} ou le bouton Arrêter pour terminer.")
            : _svc.State switch
        {
            CaptureState.Recording => ("Prêt à capturer", $"{hk} sauve les {clipLen}. {Ui.RecordHotkeyText(s)} lance un enregistrement libre."),
            CaptureState.Paused => ("En pause", "Rien n'est enregistré. Reprends quand tu veux."),
            CaptureState.Downloading => ("Presque prêt…", _svc.StatusDetail),
            CaptureState.Detecting => ("Presque prêt…", _svc.StatusDetail),
            CaptureState.Error => ("Petit souci", _svc.StatusDetail + " Essaie Pause puis Reprendre, ou redétecte la carte graphique dans les paramètres."),
            _ => ("Démarrage…", "Clipr se prépare."),
        };
        _progress.Visibility = _svc.State == CaptureState.Downloading ? Visibility.Visible : Visibility.Collapsed;
        _progress.Value = _svc.DownloadProgress;
        _saveButton.IsEnabled = rec && !recFree;
        _recButton.IsEnabled = rec && !_svc.IsFinishingRecording;
        _pauseButton.IsEnabled = !recFree;
        _pauseLabel.Text = _svc.State == CaptureState.Paused ? "Reprendre" : "Pause";
        _recLabel.Text = recFree ? "Arrêter" : "Enregistrer";
        _recButtonIcon.Data = Geometry.Parse(recFree ? StopIcon : RecIcon);
        if (_svc.IsRecording) { if (!_tick.IsEnabled) _tick.Start(); } else _tick.Stop();
        if (recFree != _wasRecording) { _wasRecording = recFree; Ui.Pop(_coreGroup, recFree ? 0.7 : 1.15); Ui.Enter(_title, 0, 8, 260); }

        var color = recFree ? Ui.Color("RecColor") : rec ? Ui.Color("AccentColor") : Ui.Color("Surface3Color");
        _core.Fill = new SolidColorBrush(color);
        _ring1.Stroke = _ring2.Stroke = new SolidColorBrush(color);
        ((System.Windows.Media.Effects.DropShadowEffect)_core.Effect).Opacity = rec ? 0.55 : 0;
        ((System.Windows.Media.Effects.DropShadowEffect)_core.Effect).Color = color;
        if (!_svc.IsSaving) _coreIcon.Data = Geometry.Parse(recFree ? StopIcon : DotIcon);
        if (rec && Ui.AnimationsEnabled) StartPulse(recFree); else StopPulse();

        _facts.Children.Clear();
        _facts.Children.Add(Fact("Durée du clip", s.ClipSeconds < 60 ? $"{s.ClipSeconds} s" : $"{s.ClipSeconds / 60} min"));
        _facts.Children.Add(Fact("Image", $"{s.Fps} im/s · {s.Quality}"));
        _facts.Children.Add(Fact("Encodage", string.IsNullOrEmpty(s.Encoder) ? "—" : Ffmpeg.FriendlyName(s.Encoder).Split(' ')[0]));
    }

    private static Border Fact(string label, string value)
    {
        var sp = new StackPanel();
        sp.Children.Add(Ui.Text(label, "Sub", 12.5));
        var v = Ui.Text(value, "Body", 17);
        v.FontWeight = FontWeights.SemiBold;
        v.Margin = new Thickness(0, 4, 0, 0);
        sp.Children.Add(v);
        var card = Ui.Card(sp, new Thickness(18, 14, 18, 14));
        card.Margin = new Thickness(6, 0, 6, 0);
        return card;
    }

    private bool _pulseFast;

    private void StartPulse(bool fast)
    {
        if (_pulse != null && _pulseFast == fast) return;
        StopPulse();
        _pulseFast = fast;
        _pulse = new Storyboard { RepeatBehavior = RepeatBehavior.Forever, SpeedRatio = fast ? 1.6 : 1 };
        AddRing(_pulse, _ring1, 0);
        AddRing(_pulse, _ring2, 1.1);
        _pulse.Begin(this, true);
    }

    private static void AddRing(Storyboard sb, Ellipse ring, double delay)
    {
        var dur = TimeSpan.FromSeconds(2.2);
        var begin = TimeSpan.FromSeconds(delay);
        foreach (var prop in new[] { "(UIElement.RenderTransform).(ScaleTransform.ScaleX)", "(UIElement.RenderTransform).(ScaleTransform.ScaleY)" })
        {
            var a = new DoubleAnimation(1, 1.9, dur) { BeginTime = begin, EasingFunction = Ui.Out };
            Storyboard.SetTarget(a, ring);
            Storyboard.SetTargetProperty(a, new PropertyPath(prop));
            sb.Children.Add(a);
        }
        var o = new DoubleAnimation(0.55, 0, dur) { BeginTime = begin };
        Storyboard.SetTarget(o, ring);
        Storyboard.SetTargetProperty(o, new PropertyPath(UIElement.OpacityProperty));
        sb.Children.Add(o);
        // keep total duration identical for both rings so the loop stays in phase
        sb.Duration = TimeSpan.FromSeconds(2.2 * 1.0 + 1.1);
    }

    private void StopPulse()
    {
        if (_pulse == null) return;
        _pulse.Stop(this);
        _pulse = null;
        _ring1.Opacity = _ring2.Opacity = 0;
    }

    private void OnSaveStarted()
    {
        // quick "breathing" squeeze while the clip is written
        var st = new ScaleTransform(1, 1);
        _coreGroup.RenderTransformOrigin = new Point(0.5, 0.5);
        _coreGroup.RenderTransform = st;
        var a = new DoubleAnimation(1, 0.86, TimeSpan.FromMilliseconds(380)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase() };
        st.BeginAnimation(ScaleTransform.ScaleXProperty, a);
        st.BeginAnimation(ScaleTransform.ScaleYProperty, a);
    }

    private void OnSaved(string path, bool recording)
    {
        if (_coreGroup.RenderTransform is ScaleTransform st)
        {
            st.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        }
        // green flash, check mark pop and an expanding burst ring
        var green = Ui.Color("GreenColor");
        var fill = new SolidColorBrush(Ui.Color("AccentColor"));
        _core.Fill = fill;
        fill.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(green, TimeSpan.FromMilliseconds(180)));
        _coreIcon.Data = Geometry.Parse(CheckIcon);
        _coreIcon.Fill = Brushes.Transparent;
        Ui.Pop(_coreGroup, 1.25);

        _burst.Stroke = new SolidColorBrush(green);
        _burst.StrokeThickness = 4;
        var bs = (ScaleTransform)_burst.RenderTransform;
        Ui.Animate(bs, ScaleTransform.ScaleXProperty, 2.3, 650, Ui.Out, 0, 1);
        Ui.Animate(bs, ScaleTransform.ScaleYProperty, 2.3, 650, Ui.Out, 0, 1);
        Ui.Animate(_burst, OpacityProperty, 0, 650, Ui.Out, 0, 0.9);

        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            _coreIcon.Fill = Brushes.White;
            _coreIcon.Data = Geometry.Parse(DotIcon);
            Refresh();
        };
        timer.Start();
        LoadRecent();
    }

    private void LoadRecent()
    {
        var clips = ClipLibrary.List(_svc.Settings.OutputFolder).Take(4).ToList();
        _recent.Children.Clear();
        if (clips.Count == 0)
        {
            var empty = Ui.Text($"Tes clips apparaîtront ici. Essaie {Ui.HotkeyText(_svc.Settings)} en jeu !", "Sub");
            empty.Margin = new Thickness(4, 0, 0, 0);
            _recent.Children.Add(empty);
            return;
        }
        int i = 0;
        foreach (var c in clips)
        {
            var card = ClipCard.Build(c, small: true, onDelete: null);
            card.Margin = new Thickness(0, 0, 14, 0);
            _recent.Children.Add(card);
            Ui.Enter(card, 40 * i++);
            _ = ClipLibrary.LoadAsync(c, _svc.FfmpegPath);
        }
    }
}
