using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace Clipr.UI;

/// <summary>
/// Home: a compact live status, then the two things you actually do — save the last seconds
/// (duration chosen right there) and start/stop a free recording — and the latest clips.
/// </summary>
public sealed class HomePage : UserControl
{
    private const string CheckIcon = "M6,12.5 L10,16.5 L18,8";
    private const string DotIcon = "M12,8 A4,4 0 1 1 11.99,8 Z";
    private const string SaveIcon = "M12,4 L12,15 M7,10.5 L12,15.5 L17,10.5 M5,20 L19,20";
    private const string PauseIcon = "M9,6 L9,18 M15,6 L15,18";
    private const string PlayIcon = "M8,5.5 L18,12 L8,18.5 Z";
    private static readonly int[] Durations = { 15, 30, 60, 120, 300 };

    private readonly ClipService _svc;
    private readonly Action<int> _navigate;

    // status
    private readonly TextBlock _title = Ui.Text("", "H1", 24);
    private readonly TextBlock _subtitle = Ui.Text("", "Sub", 13.5);
    private readonly TextBlock _facts = Ui.Text("", "Sub", 12.5);
    private readonly Ellipse _ring1 = Ring(), _ring2 = Ring(), _burst = Ring();
    private readonly Ellipse _core = new() { Width = 56, Height = 56 };
    private readonly Path _coreIcon = new()
    {
        Width = 22, Height = 22, Stretch = Stretch.Uniform, Stroke = Brushes.White, Fill = Brushes.White,
        StrokeThickness = 3, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
    };
    private readonly Grid _coreGroup = new() { Width = 56, Height = 56 };
    private readonly DropShadowEffect _coreGlow = new() { BlurRadius = 24, ShadowDepth = 0, Opacity = 0.5 };
    private readonly ProgressBar _progress = new() { Height = 4, Maximum = 1, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 10, 0, 0), BorderThickness = new Thickness(0) };
    private readonly Button _pauseButton;
    private readonly TextBlock _pauseLabel;
    private readonly Path _pauseIcon;

    // instant clip tile
    private readonly Segmented _duration;
    private readonly Button _saveButton;
    private readonly TextBlock _saveLabel;
    private readonly TextBlock _saveKey = new();

    // free recording tile
    private readonly Grid _recButton = new() { Width = 76, Height = 76, Cursor = Cursors.Hand, Background = Brushes.Transparent };
    private readonly Rectangle _recShape = new() { Width = 30, Height = 30, RadiusX = 15, RadiusY = 15 };
    private readonly Ellipse _recRing = new() { StrokeThickness = 3 };
    private readonly ScaleTransform _recScale = new(1, 1);
    private readonly TextBlock _recTime = new() { Text = "00:00", FontSize = 30, FontWeight = FontWeights.SemiBold };
    private readonly TextBlock _recState = Ui.Text("", "Sub", 13);
    private readonly TextBlock _recKey = new();
    private bool _recShown;

    private readonly System.Windows.Threading.DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private bool _wasRecording;
    private readonly StackPanel _recent = new() { Orientation = Orientation.Horizontal };
    private readonly StackPanel _recentSection = new();
    private bool _recentDirty = true;
    private Storyboard? _pulse;

    public HomePage(ClipService svc, Action<int> navigate)
    {
        _svc = svc;
        _navigate = navigate;

        // ---------- Status ----------
        var indicator = new Grid { Width = 96, Height = 96 };
        indicator.Children.Add(_ring1);
        indicator.Children.Add(_ring2);
        indicator.Children.Add(_burst);
        _coreGroup.Children.Add(_core);
        _coreGroup.Children.Add(_coreIcon);
        indicator.Children.Add(_coreGroup);
        _core.Effect = _coreGlow;

        _pauseButton = Ui.Button("Pause", "GhostButton", () => _svc.SetPaused(_svc.State != CaptureState.Paused), PauseIcon);
        _pauseLabel = (TextBlock)((StackPanel)_pauseButton.Content).Children[^1];
        _pauseIcon = (Path)((ContentControl)((StackPanel)_pauseButton.Content).Children[0]).Content;
        _pauseButton.VerticalAlignment = VerticalAlignment.Center;
        _pauseButton.ToolTip = "Met la capture en pause : rien n'est gardé en mémoire.";

        var statusText = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(18, 0, 16, 0) };
        statusText.Children.Add(_title);
        _subtitle.Margin = new Thickness(0, 4, 0, 0);
        statusText.Children.Add(_subtitle);
        _facts.Margin = new Thickness(0, 6, 0, 0);
        _facts.Opacity = 0.8;
        statusText.Children.Add(_facts);
        _progress.Foreground = Ui.Brush("Accent");
        _progress.Background = Ui.Brush("Surface3");
        statusText.Children.Add(_progress);

        var statusGrid = new Grid();
        statusGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        statusGrid.ColumnDefinitions.Add(new ColumnDefinition());
        statusGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        statusGrid.Children.Add(indicator);
        Grid.SetColumn(statusText, 1);
        statusGrid.Children.Add(statusText);
        Grid.SetColumn(_pauseButton, 2);
        statusGrid.Children.Add(_pauseButton);
        var status = Ui.Card(statusGrid, new Thickness(14, 10, 22, 10));

        // ---------- Tile: instant clip ----------
        var clipTile = new StackPanel();
        clipTile.Children.Add(TileHeader(SaveIcon, "Accent", "Clip instantané", "Sauve ce qui vient de se passer."));
        var durLabel = Ui.Text("DURÉE", "H2");
        durLabel.Margin = new Thickness(2, 18, 0, 8);
        clipTile.Children.Add(durLabel);
        _duration = new Segmented(new[] { "15 s", "30 s", "1 min", "2 min", "5 min" }, Math.Max(0, Array.IndexOf(Durations, svc.Settings.ClipSeconds)));
        _duration.HorizontalAlignment = HorizontalAlignment.Stretch;
        _duration.SelectionChanged += i =>
        {
            var s = _svc.Settings.Clone();
            s.ClipSeconds = Durations[i];
            _svc.ApplySettings(s);
        };
        clipTile.Children.Add(_duration);
        _saveButton = Ui.Button("", "PrimaryButton", () => _svc.SaveClip(), SaveIcon);
        _saveLabel = (TextBlock)((StackPanel)_saveButton.Content).Children[^1];
        _saveButton.Margin = new Thickness(0, 16, 0, 0);
        _saveButton.Padding = new Thickness(18, 14, 18, 14);
        _saveButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        clipTile.Children.Add(_saveButton);
        clipTile.Children.Add(KeyHint(_saveKey));

        // ---------- Tile: free recording ----------
        var recTile = new StackPanel();
        recTile.Children.Add(TileHeader("M12,7 A5,5 0 1 1 11.99,7 Z", "Rec", "Enregistrement libre", "Démarre, joue, arrête quand tu veux."));
        _recRing.Stroke = Ui.Brush("Rec");
        _recShape.Fill = Ui.Brush("Rec");
        var recHover = new Ellipse { Fill = Ui.Brush("Rec"), Opacity = 0 };
        _recButton.Children.Add(recHover);
        _recButton.Children.Add(_recRing);
        _recButton.Children.Add(_recShape);
        _recButton.RenderTransformOrigin = new Point(0.5, 0.5);
        _recButton.RenderTransform = _recScale;
        _recButton.ToolTip = "Démarrer / arrêter l'enregistrement";
        _recButton.MouseEnter += (_, _) => { Ui.Animate(recHover, OpacityProperty, 0.12, 160); Scale(_recScale, 1.05, 220); };
        _recButton.MouseLeave += (_, _) => { Ui.Animate(recHover, OpacityProperty, 0, 220); Scale(_recScale, 1, 260); };
        _recButton.MouseLeftButtonDown += (_, e) => { if (_recButton.IsEnabled) Scale(_recScale, 0.92, 90); e.Handled = true; };
        _recButton.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (!_recButton.IsEnabled) return;
            Scale(_recScale, 1.05, 380, new ElasticEase { Oscillations = 1, Springiness = 5 });
            Sounds.Play(Sfx.Click);
            _svc.ToggleRecording();
        };

        _recTime.FontFamily = (FontFamily)Application.Current.Resources["DisplayFont"];
        _recTime.Foreground = Ui.Brush("Text");
        var recTexts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(18, 0, 0, 0) };
        recTexts.Children.Add(_recTime);
        recTexts.Children.Add(_recState);
        var recRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 18, 0, 0) };
        recRow.Children.Add(_recButton);
        recRow.Children.Add(recTexts);
        recTile.Children.Add(recRow);
        recTile.Children.Add(KeyHint(_recKey));

        var tiles = new Grid { Margin = new Thickness(0, 16, 0, 0) };
        tiles.ColumnDefinitions.Add(new ColumnDefinition());
        tiles.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        tiles.ColumnDefinitions.Add(new ColumnDefinition());
        var clipCard = Ui.Card(clipTile);
        var recCard = Ui.Card(recTile);
        tiles.Children.Add(clipCard);
        Grid.SetColumn(recCard, 2);
        tiles.Children.Add(recCard);

        // ---------- Recent clips ----------
        var recentHeader = new DockPanel { Margin = new Thickness(0, 26, 0, 0) };
        var seeAll = new TextBlock { Text = "Tout voir  →", Foreground = Ui.Brush("SubText"), FontSize = 13, Cursor = Cursors.Hand };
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

        var root = new StackPanel { Margin = new Thickness(0, 0, 8, 8) };
        root.Children.Add(status);
        root.Children.Add(tiles);
        root.Children.Add(_recentSection);
        Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };

        Ui.Enter(status, 0);
        Ui.Enter(clipCard, 60);
        Ui.Enter(recCard, 110);
        Ui.Enter(_recentSection, 170);

        _svc.StateChanged += Refresh;
        _svc.RecordingChanged += Refresh;
        _svc.SettingsChanged += OnSettingsChanged;
        _svc.SaveStarted += OnSaveStarted;
        _svc.ClipSaved += OnSaved;
        ClipLibrary.Deleted += OnDeleted;
        ClipLibrary.Changed += OnLibraryChanged;
        Theme.Changed += Refresh;
        _tick.Tick += (_, _) => UpdateTimer();
        Unloaded += (_, _) => { StopPulse(); _tick.Stop(); };
        Loaded += (_, _) => { Refresh(); if (_recentDirty) LoadRecent(); };
    }

    public void Detach()
    {
        _svc.StateChanged -= Refresh;
        _svc.RecordingChanged -= Refresh;
        _svc.SettingsChanged -= OnSettingsChanged;
        _svc.SaveStarted -= OnSaveStarted;
        _svc.ClipSaved -= OnSaved;
        ClipLibrary.Deleted -= OnDeleted;
        ClipLibrary.Changed -= OnLibraryChanged;
        Theme.Changed -= Refresh;
        _tick.Stop();
    }

    // ---------------- building blocks ----------------

    private static FrameworkElement TileHeader(string icon, string colorKey, string title, string hint)
    {
        var c = Ui.Brush(colorKey);
        var badge = new Grid { Width = 38, Height = 38 };
        badge.Children.Add(new Border { CornerRadius = new CornerRadius(11), Background = c, Opacity = 0.16 });
        badge.Children.Add(Ui.Icon(icon, 18, c, 2));
        if (colorKey == "Rec") ((Path)badge.Children[1]).Fill = c;
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        var t = Ui.Text(title, "Body", 15.5);
        t.FontWeight = FontWeights.SemiBold;
        texts.Children.Add(t);
        texts.Children.Add(Ui.Text(hint, "Sub", 12.5));
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(badge);
        row.Children.Add(texts);
        return row;
    }

    private static FrameworkElement KeyHint(TextBlock keyText)
    {
        keyText.FontSize = 12;
        keyText.FontWeight = FontWeights.SemiBold;
        keyText.Foreground = Ui.Brush("Text");
        var cap = new Border
        {
            Background = Ui.Brush("Surface2"), BorderBrush = Ui.Brush("Line"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6), Padding = new Thickness(7, 2, 7, 3), Child = keyText, Margin = new Thickness(8, 0, 0, 0),
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 14, 0, 0) };
        var l = Ui.Text("Raccourci", "Sub", 12.5);
        l.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(l);
        row.Children.Add(cap);
        return row;
    }

    private static Ellipse Ring() => new()
    {
        Width = 56, Height = 56, StrokeThickness = 2, Opacity = 0,
        RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform(1, 1),
    };

    private static void Scale(ScaleTransform st, double to, double ms, IEasingFunction? ease = null)
    {
        Ui.Animate(st, ScaleTransform.ScaleXProperty, to, ms, ease);
        Ui.Animate(st, ScaleTransform.ScaleYProperty, to, ms, ease);
    }

    // ---------------- state ----------------

    private void OnSettingsChanged()
    {
        _duration.SetSelected(Math.Max(0, Array.IndexOf(Durations, _svc.Settings.ClipSeconds)));
        _recentDirty = true;
        Refresh();
        if (IsLoaded) LoadRecent();
    }

    private void UpdateTimer()
    {
        if (!_svc.IsRecording) { _tick.Stop(); return; }
        _recTime.Text = Ui.FormatElapsed(_svc.RecordingElapsed);
    }

    private void Refresh()
    {
        var s = _svc.Settings;
        bool rec = _svc.State == CaptureState.Recording;
        bool recFree = _svc.IsRecording || _svc.IsFinishingRecording;

        (_title.Text, _subtitle.Text) = recFree
            ? (_svc.IsFinishingRecording ? "Finalisation…" : "Enregistrement en cours",
               _svc.IsFinishingRecording ? "Ton enregistrement est en train d'être sauvegardé." : "Les clips instantanés reprennent dès que tu arrêtes.")
            : _svc.State switch
            {
                CaptureState.Recording => ("Prêt à capturer", "Clipr garde les dernières secondes en mémoire, sans ralentir ton PC."),
                CaptureState.Paused => ("En pause", "Rien n'est enregistré. Reprends quand tu veux."),
                CaptureState.Downloading => ("Presque prêt…", _svc.StatusDetail),
                CaptureState.Detecting => ("Presque prêt…", _svc.StatusDetail),
                CaptureState.Error => ("Petit souci", _svc.StatusDetail + " Essaie Pause puis Reprendre, ou redétecte la carte graphique dans les paramètres."),
                _ => ("Démarrage…", "Clipr se prépare."),
            };
        string enc = string.IsNullOrEmpty(s.Encoder) ? "" : " · " + Ffmpeg.FriendlyName(s.Encoder).Split(' ')[0];
        _facts.Text = $"{s.Fps} im/s · qualité {s.Quality.ToString().ToLowerInvariant()}{enc}";
        _progress.Visibility = _svc.State == CaptureState.Downloading ? Visibility.Visible : Visibility.Collapsed;
        _progress.Value = _svc.DownloadProgress;

        bool paused = _svc.State == CaptureState.Paused;
        _pauseButton.IsEnabled = !recFree && (rec || paused);
        _pauseLabel.Text = paused ? "Reprendre" : "Pause";
        _pauseIcon.Data = Geometry.Parse(paused ? PlayIcon : PauseIcon);
        _pauseIcon.Fill = paused ? Ui.Brush("Text") : null;

        // instant clip tile
        _saveLabel.Text = s.ClipSeconds < 60 ? $"Sauver les {s.ClipSeconds} dernières secondes"
            : s.ClipSeconds == 60 ? "Sauver la dernière minute" : $"Sauver les {s.ClipSeconds / 60} dernières minutes";
        _saveButton.IsEnabled = rec && !recFree;
        _saveKey.Text = Ui.HotkeyText(s);

        // free recording tile
        _recKey.Text = Ui.RecordHotkeyText(s);
        _recButton.IsEnabled = rec && !_svc.IsFinishingRecording;
        _recButton.Opacity = _recButton.IsEnabled || recFree ? 1 : 0.45;
        _recState.Text = _svc.IsFinishingRecording ? "Finalisation…" : _svc.IsRecording ? "En cours — clique pour arrêter" : rec ? "Clique pour démarrer" : "Disponible quand la capture tourne";
        if (_svc.IsRecording) { if (!_tick.IsEnabled) _tick.Start(); UpdateTimer(); }
        else { _tick.Stop(); if (!_svc.IsFinishingRecording) _recTime.Text = "00:00"; }
        _recTime.Foreground = _svc.IsRecording ? Ui.Brush("Rec") : Ui.Brush("Text");
        MorphRecButton(_svc.IsRecording);

        if (recFree != _wasRecording) { _wasRecording = recFree; Ui.Pop(_coreGroup, recFree ? 0.7 : 1.15); Ui.Enter(_title, 0, 8, 260); }

        var key = recFree ? "Rec" : rec ? "Accent" : "Surface3";
        if (!_svc.IsSaving) _core.Fill = Ui.Brush(key);
        _ring1.Stroke = _ring2.Stroke = Ui.Brush(key);
        _coreGlow.Opacity = rec ? 0.5 : 0;
        _coreGlow.Color = recFree ? Theme.Parse(Theme.RecHex) : Theme.AccentColor;
        if (!_svc.IsSaving) _coreIcon.Data = Geometry.Parse(DotIcon);
        if (rec && Ui.AnimationsEnabled) StartPulse(recFree); else StopPulse();
    }

    /// <summary>Round dot → rounded square while recording (and back).</summary>
    private void MorphRecButton(bool recording)
    {
        if (recording == _recShown && _recShape.IsLoaded) return;
        _recShown = recording;
        double size = recording ? 24 : 30, radius = recording ? 6 : 15;
        var ease = new BackEase { Amplitude = 0.4, EasingMode = EasingMode.EaseOut };
        Ui.Animate(_recShape, WidthProperty, size, 320, ease);
        Ui.Animate(_recShape, HeightProperty, size, 320, ease);
        Ui.Animate(_recShape, Rectangle.RadiusXProperty, radius, 320, Ui.Out);
        Ui.Animate(_recShape, Rectangle.RadiusYProperty, radius, 320, Ui.Out);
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
            var a = new DoubleAnimation(1, 1.7, dur) { BeginTime = begin, EasingFunction = Ui.Out };
            Storyboard.SetTarget(a, ring);
            Storyboard.SetTargetProperty(a, new PropertyPath(prop));
            sb.Children.Add(a);
        }
        var o = new DoubleAnimation(0.55, 0, dur) { BeginTime = begin };
        Storyboard.SetTarget(o, ring);
        Storyboard.SetTargetProperty(o, new PropertyPath(UIElement.OpacityProperty));
        sb.Children.Add(o);
        sb.Duration = TimeSpan.FromSeconds(2.2 + 1.1);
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
        var fill = new SolidColorBrush(Theme.AccentColor);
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
        _recentDirty = true;
        LoadRecent();
    }

    private void OnLibraryChanged()
    {
        _recentDirty = true;
        if (IsLoaded) LoadRecent();
    }

    private void OnDeleted(string path)
    {
        _recentDirty = true;
        if (IsLoaded) LoadRecent();
    }

    private void LoadRecent()
    {
        _recentDirty = false;
        var clips = ClipLibrary.ListAll(_svc.Settings.OutputFolder).Take(4).ToList();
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
