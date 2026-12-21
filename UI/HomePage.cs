using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace Clipr.UI;

/// <summary>
/// Home: one status line, then three big actions you simply click — Clip, Enregistrer, Capture d'écran —
/// each showing its keyboard shortcut, and the latest clips.
/// </summary>
public sealed class HomePage : UserControl
{
    private const string ClipIcon = "M12,4 L12,15 M7,10.5 L12,15.5 L17,10.5 M5,20 L19,20";
    private const string CheckIcon = "M6,12.5 L10,16.5 L18,8";
    private const string PauseIcon = "M9,6 L9,18 M15,6 L15,18";
    private const string PlayIcon = "M8,5.5 L18,12 L8,18.5 Z";
    private const string RetryIcon = "M19,12 A7,7 0 1 1 16.5,6.6 M17,3 L17,7 L13,7";
    private static readonly int[] Durations = { 15, 30, 60, 120, 300 };

    private readonly ClipService _svc;
    private readonly Action<int> _navigate;

    // status line
    private readonly TextBlock _title = Ui.Text("", "H1", 26);
    private readonly TextBlock _subtitle = Ui.Text("", "Sub", 13.5);
    private readonly Ellipse _dot = new() { Width = 9, Height = 9, Margin = new Thickness(0, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly ProgressBar _progress = new() { Height = 4, Maximum = 1, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 10, 0, 0), BorderThickness = new Thickness(0) };
    private readonly Border _pause;
    private Storyboard? _pulse;

    private readonly Tile _clip, _rec, _shot;
    private readonly TextBlock _durationChip = new() { FontSize = 12, FontWeight = FontWeights.SemiBold };
    private readonly System.Windows.Threading.DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private bool _flashing;

    private readonly StackPanel _recent = new() { Orientation = Orientation.Horizontal };
    private readonly StackPanel _recentSection = new();
    private bool _recentDirty = true;

    public HomePage(ClipService svc, Action<int> navigate)
    {
        _svc = svc;
        _navigate = navigate;

        // ---------- status ----------
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
        titleRow.Children.Add(_dot);
        titleRow.Children.Add(_title);
        var statusText = new StackPanel();
        statusText.Children.Add(titleRow);
        _subtitle.Margin = new Thickness(18, 4, 0, 0);
        statusText.Children.Add(_subtitle);
        _progress.Foreground = Ui.Brush("Accent");
        _progress.Background = Ui.Brush("Surface3");
        statusText.Children.Add(_progress);
        _pause = Ui.IconButton(PauseIcon, Lang.T("Pause"), () =>
        {
            if (_svc.State == CaptureState.Error) _svc.RetryNow();
            else _svc.SetPaused(_svc.State != CaptureState.Paused);
        });
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 22) };
        DockPanel.SetDock(_pause, Dock.Right);
        header.Children.Add(_pause);
        header.Children.Add(statusText);

        // ---------- the three actions ----------
        _clip = new Tile(ClipIcon, "Accent", Lang.T("Clip"), () => _svc.SaveClip());
        _rec = new Tile("M12,6.5 A5.5,5.5 0 1 1 11.99,6.5 Z", "Rec", Lang.T("Enregistrer"), () => _svc.ToggleRecording(), filledIcon: true);
        _shot = new Tile(ClipCard.ShotIcon, "Text", Lang.T("Capture d'écran"), () => _svc.TakeScreenshot());

        // duration of the clip: a small chip in the corner of its tile, opens a short list
        var chip = new Border
        {
            CornerRadius = new CornerRadius(9), Background = Ui.Brush("Surface3"), Padding = new Thickness(9, 4, 7, 4), Cursor = Cursors.Hand,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, ToolTip = Lang.T("Durée du clip"),
        };
        var chipRow = new StackPanel { Orientation = Orientation.Horizontal };
        _durationChip.Foreground = Ui.Brush("Text");
        chipRow.Children.Add(_durationChip);
        chipRow.Children.Add(new ContentControl { Content = Ui.Icon("M7,10 L12,15 L17,10", 10, Ui.Brush("SubText"), 2), Margin = new Thickness(5, 1, 0, 0), Focusable = false });
        chip.Child = chipRow;
        chip.MouseLeftButtonDown += (_, e) => e.Handled = true;
        chip.MouseLeftButtonUp += (_, e) => { e.Handled = true; OpenDurations(chip); };
        _clip.Corner.Children.Add(chip);

        var tiles = new UniformGrid { Rows = 1, Columns = 3 };
        _clip.Root.Margin = new Thickness(0, 0, 8, 0);
        _rec.Root.Margin = new Thickness(8, 0, 8, 0);
        _shot.Root.Margin = new Thickness(8, 0, 0, 0);
        tiles.Children.Add(_clip.Root);
        tiles.Children.Add(_rec.Root);
        tiles.Children.Add(_shot.Root);

        // ---------- recent ----------
        var recentHeader = new DockPanel { Margin = new Thickness(0, 30, 0, 0) };
        var seeAll = new TextBlock { Text = Lang.T("Tout voir  →"), Foreground = Ui.Brush("SubText"), FontSize = 13, Cursor = Cursors.Hand };
        seeAll.MouseEnter += (_, _) => seeAll.Foreground = Ui.Brush("Text");
        seeAll.MouseLeave += (_, _) => seeAll.Foreground = Ui.Brush("SubText");
        seeAll.MouseLeftButtonUp += (_, _) => _navigate(1);
        DockPanel.SetDock(seeAll, Dock.Right);
        recentHeader.Children.Add(seeAll);
        var h2 = Ui.Text(Lang.T("RÉCENTS"), "H2");
        h2.Margin = new Thickness(4, 0, 0, 0);
        recentHeader.Children.Add(h2);
        _recentSection.Children.Add(recentHeader);
        _recent.Margin = new Thickness(0, 12, 0, 0);
        _recentSection.Children.Add(_recent);

        var root = new StackPanel { Margin = new Thickness(0, 0, 8, 8) };
        root.Children.Add(header);
        root.Children.Add(tiles);
        root.Children.Add(_recentSection);
        Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };

        Ui.Enter(header, 0);
        Ui.Enter(_clip.Root, 50);
        Ui.Enter(_rec.Root, 100);
        Ui.Enter(_shot.Root, 150);
        Ui.Enter(_recentSection, 200);

        _svc.StateChanged += Refresh;
        _svc.RecordingChanged += Refresh;
        _svc.SettingsChanged += OnSettingsChanged;
        _svc.SaveStarted += OnSaveStarted;
        _svc.ClipSaved += OnSaved;
        _svc.ShotSaved += OnShot;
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
        _svc.ShotSaved -= OnShot;
        ClipLibrary.Deleted -= OnDeleted;
        ClipLibrary.Changed -= OnLibraryChanged;
        Theme.Changed -= Refresh;
        _tick.Stop();
    }

    // ---------------- a big clickable action ----------------

    private sealed class Tile
    {
        public readonly Border Root;
        public readonly Grid Corner = new();
        public readonly TextBlock Title, Sub, Key = new(), Big = new();
        public readonly Grid Badge = new() { Width = 54, Height = 54, HorizontalAlignment = HorizontalAlignment.Left };
        public readonly Path Icon;
        public readonly Border BadgeBg, Flash;
        private readonly Border _hover, _ring;
        private readonly TranslateTransform _lift = new();
        private readonly ScaleTransform _press = new(1, 1);
        private readonly Action _onClick;
        public bool Enabled = true;

        public Tile(string icon, string colorKey, string title, Action onClick, bool filledIcon = false)
        {
            _onClick = onClick;
            var c = Ui.Brush(colorKey);
            BadgeBg = new Border { CornerRadius = new CornerRadius(27), Background = c, Opacity = 0.15 };
            Badge.Children.Add(BadgeBg);
            Icon = Ui.Icon(icon, 24, c, 2);
            if (filledIcon) Icon.Fill = c;
            Icon.RenderTransformOrigin = new Point(0.5, 0.5);
            Badge.Children.Add(Icon);

            Title = Ui.Text(title, "Body", 17);
            Title.FontWeight = FontWeights.SemiBold;
            Title.Margin = new Thickness(0, 18, 0, 3);
            Sub = Ui.Text("", "Sub", 13);
            Sub.MinHeight = 36;
            Big.FontSize = 15; Big.FontWeight = FontWeights.SemiBold; Big.Visibility = Visibility.Collapsed;
            Big.FontFamily = (FontFamily)Application.Current.Resources["DisplayFont"];

            Key.FontSize = 12; Key.FontWeight = FontWeights.SemiBold; Key.Foreground = Ui.Brush("Text");
            var cap = new Border
            {
                Background = Ui.Brush("Surface2"), BorderBrush = Ui.Brush("Line"), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6), Padding = new Thickness(7, 2, 7, 3), Child = Key,
                HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 14, 0, 0), ToolTip = "Raccourci clavier",
            };

            var sp = new StackPanel();
            var top = new Grid();
            top.Children.Add(Badge);
            top.Children.Add(Corner);
            sp.Children.Add(top);
            sp.Children.Add(Title);
            sp.Children.Add(Sub);
            sp.Children.Add(cap);

            _hover = new Border { CornerRadius = new CornerRadius(18), Background = Brushes.White, Opacity = 0, IsHitTestVisible = false };
            _ring = new Border { CornerRadius = new CornerRadius(18), BorderBrush = c, BorderThickness = new Thickness(1.5), Opacity = 0, IsHitTestVisible = false };
            Flash = new Border { CornerRadius = new CornerRadius(18), Background = Brushes.White, Opacity = 0, IsHitTestVisible = false };
            var g = new Grid();
            g.Children.Add(new Border { Padding = new Thickness(20, 20, 20, 18), Child = sp });
            g.Children.Add(_hover);
            g.Children.Add(_ring);
            g.Children.Add(Flash);

            var tg = new TransformGroup();
            tg.Children.Add(_press);
            tg.Children.Add(_lift);
            var card = new Border
            {
                CornerRadius = new CornerRadius(18), Background = Ui.Brush("Surface"), BorderBrush = Ui.Brush("Line"), BorderThickness = new Thickness(1),
                Child = g, RenderTransformOrigin = new Point(0.5, 0.5),
            };
            // Root only holds the card: page entrance animations replace Root's transform, not the card's
            Root = new Border { Child = card, Cursor = Cursors.Hand };
            card.RenderTransform = tg;
            Root.MouseEnter += (_, _) =>
            {
                if (!Enabled) return;
                Ui.Animate(_hover, UIElement.OpacityProperty, 0.035, 160);
                Ui.Animate(_lift, TranslateTransform.YProperty, -3, 240);
                Ui.Animate(_ring, UIElement.OpacityProperty, 0.55, 200);
            };
            Root.MouseLeave += (_, _) =>
            {
                Ui.Animate(_hover, UIElement.OpacityProperty, 0, 220);
                Ui.Animate(_lift, TranslateTransform.YProperty, 0, 260);
                Ui.Animate(_ring, UIElement.OpacityProperty, Ring ? 1 : 0, 220);
                Press(1, 200);
            };
            Root.MouseLeftButtonDown += (_, e) => { if (Enabled) Press(0.965, 90); e.Handled = true; };
            Root.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                if (!Enabled) return;
                Press(1, 420, new ElasticEase { Oscillations = 1, Springiness = 5 });
                _onClick();
            };
        }

        /// <summary>Colored outline kept on (recording).</summary>
        public bool Ring;
        public void SetRing(bool on) { Ring = on; Ui.Animate(_ring, UIElement.OpacityProperty, on ? 1 : Root.IsMouseOver ? 0.55 : 0, 240); }

        private void Press(double to, double ms, IEasingFunction? ease = null)
        {
            Ui.Animate(_press, ScaleTransform.ScaleXProperty, to, ms, ease);
            Ui.Animate(_press, ScaleTransform.ScaleYProperty, to, ms, ease);
        }

        public void SetEnabled(bool on)
        {
            Enabled = on;
            Root.Cursor = on ? Cursors.Hand : Cursors.Arrow;
            Ui.Animate(Root, UIElement.OpacityProperty, on ? 1 : 0.45, 200);
        }

        public void DoFlash() => Ui.Animate(Flash, UIElement.OpacityProperty, 0, 520, Ui.Out, 0, 0.35);
    }

    private void OpenDurations(FrameworkElement anchor)
    {
        var list = new StackPanel();
        var popup = new Popup
        {
            PlacementTarget = anchor, Placement = PlacementMode.Bottom, VerticalOffset = 6, StaysOpen = false,
            AllowsTransparency = true, PopupAnimation = PopupAnimation.Fade,
        };
        foreach (var d in Durations)
        {
            int value = d;
            bool on = value == _svc.Settings.ClipSeconds;
            var t = Ui.Text(DurationText(value), "Body", 13);
            t.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
            var row = new Border { Padding = new Thickness(12, 7, 22, 7), CornerRadius = new CornerRadius(8), Cursor = Cursors.Hand, Child = t,
                Background = on ? Ui.Brush("Surface3") : Brushes.Transparent };
            row.MouseEnter += (_, _) => { if (!on) row.Background = Ui.Brush("Surface2"); };
            row.MouseLeave += (_, _) => { if (!on) row.Background = Brushes.Transparent; };
            row.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                popup.IsOpen = false;
                var s = _svc.Settings.Clone();
                s.ClipSeconds = value;
                _svc.ApplySettings(s);
                Ui.Pop(anchor, 1.12);
            };
            list.Children.Add(row);
        }
        popup.Child = new Border
        {
            Background = Ui.Brush("Surface"), BorderBrush = Ui.Brush("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12),
            Padding = new Thickness(4), Child = list, Margin = new Thickness(0, 0, 14, 14),
            Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Opacity = 0.5, Color = Colors.Black },
        };
        popup.IsOpen = true;
    }

    private static string DurationText(int s) => s < 60 ? $"{s} s" : $"{s / 60} min";

    // ---------------- state ----------------

    private void OnSettingsChanged()
    {
        _recentDirty = true;
        Refresh();
        if (IsLoaded) LoadRecent();
    }

    private void UpdateTimer()
    {
        if (!_svc.IsRecording) { _tick.Stop(); return; }
        _rec.Title.Text = Lang.T("Arrêter · ") + Ui.FormatElapsed(_svc.RecordingElapsed);
    }

    private void Refresh()
    {
        var s = _svc.Settings;
        bool rec = _svc.State == CaptureState.Recording;
        bool recFree = _svc.IsRecording || _svc.IsFinishingRecording;

        (_title.Text, _subtitle.Text) = recFree
            ? (_svc.IsFinishingRecording ? Lang.T("Finalisation…") : "Enregistrement en cours",
               _svc.IsFinishingRecording ? Lang.T("Ton enregistrement est en train d'être sauvegardé.") : Lang.T("Clique sur Arrêter quand tu as fini."))
            : _svc.State switch
            {
                CaptureState.Recording => (Lang.T("Prêt"), Lang.F("Les {0} qui viennent de se passer sont toujours gardées.", DurationText(s.ClipSeconds))),
                CaptureState.Paused => ("En pause", Lang.T("Rien n'est gardé en mémoire. Reprends quand tu veux.")),
                CaptureState.Downloading => (Lang.T("Presque prêt…"), _svc.StatusDetail),
                CaptureState.Detecting => (Lang.T("Presque prêt…"), _svc.StatusDetail),
                CaptureState.Error => ("Petit souci", _svc.StatusDetail + Lang.T(" Tu peux aussi cliquer sur Relancer.")),
                _ => (Lang.T("Démarrage…"), Lang.T("Clipr se prépare.")),
            };
        _progress.Visibility = _svc.State == CaptureState.Downloading ? Visibility.Visible : Visibility.Collapsed;
        _progress.Value = _svc.DownloadProgress;
        _dot.Fill = Ui.Brush(recFree ? "Rec" : rec ? "Green" : "SubText");
        if ((rec || recFree) && Ui.AnimationsEnabled) StartPulse(); else StopPulse();

        bool paused = _svc.State == CaptureState.Paused;
        bool error = _svc.State == CaptureState.Error;
        _pause.Visibility = (rec || paused || error) && !recFree ? Visibility.Visible : Visibility.Collapsed;
        SetIconButton(_pause, error ? RetryIcon : paused ? PlayIcon : PauseIcon, error ? Lang.T("Relancer") : paused ? Lang.T("Reprendre") : Lang.T("Pause"));

        // clip
        _durationChip.Text = DurationText(s.ClipSeconds);
        if (!_flashing && !_svc.IsSaving)
            _clip.Sub.Text = s.ClipSeconds < 60 ? Lang.F("Sauve les {0} dernières secondes.", s.ClipSeconds)
                : s.ClipSeconds == 60 ? Lang.T("Sauve la dernière minute.") : Lang.F("Sauve les {0} dernières minutes.", s.ClipSeconds / 60);
        _clip.Key.Text = Ui.HotkeyText(s);
        _clip.SetEnabled(rec && !recFree);

        // recording
        _rec.Key.Text = Ui.RecordHotkeyText(s);
        _rec.SetEnabled(rec && !_svc.IsFinishingRecording);
        if (_svc.IsRecording)
        {
            _rec.Sub.Text = Lang.T("Clique pour arrêter et sauvegarder.");
            if (!_tick.IsEnabled) _tick.Start();
            UpdateTimer();
            _rec.Title.Foreground = Ui.Brush("Rec");
            _rec.Icon.Data = Geometry.Parse("M8,8 L16,8 L16,16 L8,16 Z");
        }
        else
        {
            _tick.Stop();
            _rec.Title.Text = _svc.IsFinishingRecording ? Lang.T("Finalisation…") : Lang.T("Enregistrer");
            _rec.Title.Foreground = Ui.Brush("Text");
            _rec.Sub.Text = Lang.T("Filme librement jusqu'à ce que tu arrêtes.");
            _rec.Icon.Data = Geometry.Parse("M12,6.5 A5.5,5.5 0 1 1 11.99,6.5 Z");
        }
        if (_rec.Ring != _svc.IsRecording) { _rec.SetRing(_svc.IsRecording); Ui.Pop(_rec.Badge, _svc.IsRecording ? 0.8 : 1.15); }

        // screenshot (works even when the capture is paused)
        _shot.Key.Text = Settings.HotkeyToText(s.ShotHotkey);
        _shot.Sub.Text = Lang.T("Une image de ton écran, en un clic.");
    }

    private static void SetIconButton(Border b, string icon, string label)
    {
        b.ToolTip = label;
        if (b.Child is Grid g && g.Children[^1] is Border pad && pad.Child is StackPanel row)
        {
            if (row.Children[0] is Path p) { p.Data = Geometry.Parse(icon); p.Fill = icon == PlayIcon ? p.Stroke : null; }
            if (row.Children[1] is TextBlock t) t.Text = label;
        }
    }

    private void StartPulse()
    {
        if (_pulse != null) return;
        _pulse = new Storyboard { RepeatBehavior = RepeatBehavior.Forever, AutoReverse = true };
        var a = new DoubleAnimation(1, 0.3, TimeSpan.FromSeconds(0.9)) { EasingFunction = new SineEase() };
        Storyboard.SetTarget(a, _dot);
        Storyboard.SetTargetProperty(a, new PropertyPath(OpacityProperty));
        _pulse.Children.Add(a);
        _pulse.Begin(this, true);
    }

    private void StopPulse()
    {
        if (_pulse == null) return;
        _pulse.Stop(this);
        _pulse = null;
        _dot.Opacity = 1;
    }

    private void OnSaveStarted()
    {
        _clip.Sub.Text = Lang.T("Sauvegarde…");
        var st = new ScaleTransform(1, 1);
        _clip.Icon.RenderTransform = st;
        var a = new DoubleAnimation(1, 0.8, TimeSpan.FromMilliseconds(380)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase() };
        st.BeginAnimation(ScaleTransform.ScaleXProperty, a);
        st.BeginAnimation(ScaleTransform.ScaleYProperty, a);
    }

    private void OnSaved(string path, bool recording)
    {
        _recentDirty = true;
        LoadRecent();
        if (recording) { Ui.Pop(_rec.Badge, 1.2); return; }
        _clip.Icon.RenderTransform = new ScaleTransform(1, 1);
        Confirm(_clip, Lang.T("Clip sauvegardé !"));
    }

    private void OnShot(string path)
    {
        _shot.DoFlash();
        Confirm(_shot, Lang.T("Capture sauvegardée !"));
        _recentDirty = true;
        LoadRecent();
    }

    /// <summary>Green check in the badge for a moment, then back to normal.</summary>
    private void Confirm(Tile tile, string text)
    {
        _flashing = true;
        string old = tile.Icon.Data.ToString();
        var oldStroke = tile.Icon.Stroke;
        tile.Icon.Data = Geometry.Parse(CheckIcon);
        tile.Icon.Stroke = Ui.Brush("Green");
        tile.Sub.Text = text;
        Ui.Pop(tile.Badge, 1.25);
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            _flashing = false;
            tile.Icon.Stroke = oldStroke;
            tile.Icon.Data = Geometry.Parse(tile == _clip ? ClipIcon : ClipCard.ShotIcon);
            Refresh();
        };
        timer.Start();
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
            var empty = Ui.Text(Lang.F("Tes clips apparaîtront ici. Essaie {0} en jeu !", Ui.HotkeyText(_svc.Settings)), "Sub");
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
