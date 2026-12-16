using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace Clipr.UI;

/// <summary>
/// In-app video preview, shown over the main window: play/pause, seek, volume, open folder, delete.
/// Space = play/pause, ←/→ = 5 s, M = mute, Esc = close.
/// </summary>
public sealed class ClipPreview : Grid
{
    private const string PlayIcon = "M8,5.5 L18,12 L8,18.5 Z";
    private const string PauseIcon = "M9,6 L9,18 M15,6 L15,18";
    private const string VolumeIcon = "M4,9.5 L8,9.5 L12.5,6 L12.5,18 L8,14.5 L4,14.5 Z M16,9 A4,4 0 0 1 16,15 M18.5,6.5 A7.5,7.5 0 0 1 18.5,17.5";
    private const string MuteIcon = "M4,9.5 L8,9.5 L12.5,6 L12.5,18 L8,14.5 L4,14.5 Z M16,9.5 L21,14.5 M21,9.5 L16,14.5";

    private readonly ClipItem _item;
    private readonly MediaElement _media = new()
    {
        LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Close, ScrubbingEnabled = true,
        Stretch = Stretch.Uniform, Volume = 0.85, Opacity = 0,
    };
    private readonly Border _scrim = new() { Background = new SolidColorBrush(Color.FromArgb(0xC8, 0, 0, 0)) };
    private readonly Border _panel = new();
    private readonly ScaleTransform _panelScale = new(0.94, 0.94);
    private readonly Grid _video = new() { Background = Brushes.Black, Cursor = Cursors.Hand, ClipToBounds = true };
    private readonly Border _bigPlay = new();
    private readonly Path _playIcon, _volumeIcon;
    private readonly TextBlock _time = new() { FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, MinWidth = 92 };
    private readonly Grid _seek = new() { Height = 22, Cursor = Cursors.Hand, Background = Brushes.Transparent, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _seekFill = new() { Height = 4, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
    private readonly Ellipse _seekKnob = new() { Width = 14, Height = 14, Fill = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TranslateTransform _knobMove = new();
    private readonly ScaleTransform _knobScale = new(0.8, 0.8);

    private bool _playing, _dragging, _muted, _closing, _opened;
    private TimeSpan _duration;

    public event Action? Closed;

    public ClipPreview(ClipItem item)
    {
        _item = item;
        Focusable = true;
        FocusVisualStyle = null;

        // ---- dim background: click outside the panel to close ----
        _scrim.Opacity = 0;
        _scrim.MouseLeftButtonUp += (_, _) => Close();
        Children.Add(_scrim);

        // ---- header ----
        var title = Ui.Text(item.Title, "Body", 15);
        title.FontWeight = FontWeights.SemiBold;
        title.VerticalAlignment = VerticalAlignment.Center;
        var meta = Ui.Text("  ·  " + item.SizeText, "Sub", 13);
        meta.VerticalAlignment = VerticalAlignment.Center;
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (item.IsRecording)
            titleRow.Children.Add(new Border
            {
                Background = Ui.Brush("Rec"), CornerRadius = new CornerRadius(6), Padding = new Thickness(6, 2, 6, 2), Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = "REC", Foreground = Brushes.White, FontSize = 10.5, FontWeight = FontWeights.Bold },
            });
        titleRow.Children.Add(title);
        titleRow.Children.Add(meta);
        var close = RoundButton("M7,7 L17,17 M17,7 L7,17", "Fermer (Échap)", Close);
        DockPanel.SetDock(close, Dock.Right);
        var header = new DockPanel { Margin = new Thickness(2, 0, 0, 12) };
        header.Children.Add(close);
        header.Children.Add(titleRow);

        // ---- video ----
        var thumb = new Image { Stretch = Stretch.Uniform };
        thumb.SetBinding(Image.SourceProperty, new Binding(nameof(ClipItem.Thumb)) { Source = item });
        _video.Children.Add(thumb);
        _video.Children.Add(_media);
        _bigPlay.Width = _bigPlay.Height = 64;
        _bigPlay.CornerRadius = new CornerRadius(32);
        _bigPlay.Background = new SolidColorBrush(Color.FromArgb(0xB0, 10, 10, 14));
        _bigPlay.IsHitTestVisible = false;
        _bigPlay.Child = new Path { Data = Geometry.Parse("M0,0 L15,9 L0,18 Z"), Fill = Brushes.White, Margin = new Thickness(5, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        _bigPlay.RenderTransformOrigin = new Point(0.5, 0.5);
        _bigPlay.RenderTransform = new ScaleTransform(1, 1);
        _video.Children.Add(_bigPlay);
        _video.SizeChanged += (_, e) =>
        {
            double h = Math.Round(e.NewSize.Width * 9 / 16);
            if (Math.Abs(_video.Height - h) > 0.5 || double.IsNaN(_video.Height)) _video.Height = h;
            _video.Clip = new RectangleGeometry(new Rect(0, 0, e.NewSize.Width, h), 12, 12);
        };
        _video.MouseLeftButtonUp += (_, _) => Toggle();

        _media.Source = new Uri(item.Path);
        _media.MediaOpened += (_, _) =>
        {
            _opened = true;
            _duration = _media.NaturalDuration.HasTimeSpan ? _media.NaturalDuration.TimeSpan : TimeSpan.Zero;
            Ui.Animate(_media, OpacityProperty, 1, 200);
            UpdateTime();
        };
        _media.MediaEnded += (_, _) => { Pause(); _media.Position = TimeSpan.Zero; UpdateProgress(); };
        _media.MediaFailed += (_, e) =>
        {
            Log.Write("Preview failed: " + e.ErrorException?.Message);
            _time.Text = "Lecture impossible";
        };

        // ---- controls ----
        var playButton = new Border
        {
            Width = 40, Height = 40, CornerRadius = new CornerRadius(20), Background = Ui.Brush("Accent"), Cursor = Cursors.Hand,
            RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform(1, 1),
        };
        _playIcon = Ui.Icon(PauseIcon, 16, Ui.Brush("OnAccent"), 2.4);
        playButton.Child = _playIcon;
        playButton.MouseLeftButtonUp += (_, e) => { e.Handled = true; Ui.Pop(playButton, 0.9); Toggle(); };

        _time.Foreground = Ui.Brush("SubText");
        _time.Margin = new Thickness(14, 0, 14, 0);

        var track = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = Ui.Brush("Surface3"), VerticalAlignment = VerticalAlignment.Center };
        _seekFill.Background = Ui.Brush("Accent");
        _seekFill.VerticalAlignment = VerticalAlignment.Center;
        _seekKnob.VerticalAlignment = VerticalAlignment.Center;
        _seekKnob.Margin = new Thickness(-7, 0, 0, 0);
        var kg = new TransformGroup();
        kg.Children.Add(_knobScale);
        kg.Children.Add(_knobMove);
        _seekKnob.RenderTransformOrigin = new Point(0.5, 0.5);
        _seekKnob.RenderTransform = kg;
        _seekKnob.Effect = new DropShadowEffect { BlurRadius = 6, ShadowDepth = 1, Opacity = 0.4 };
        _seek.Children.Add(track);
        _seek.Children.Add(_seekFill);
        _seek.Children.Add(_seekKnob);
        _seek.MouseEnter += (_, _) => Knob(1.15);
        _seek.MouseLeave += (_, _) => { if (!_dragging) Knob(0.8); };
        _seek.MouseLeftButtonDown += (_, e) => { _dragging = true; _seek.CaptureMouse(); Knob(1.3); SeekTo(e.GetPosition(_seek).X); e.Handled = true; };
        _seek.MouseMove += (_, e) => { if (_dragging) SeekTo(e.GetPosition(_seek).X); };
        _seek.MouseLeftButtonUp += (_, e) => { if (!_dragging) return; _dragging = false; _seek.ReleaseMouseCapture(); Knob(_seek.IsMouseOver ? 1.15 : 0.8); e.Handled = true; };

        _volumeIcon = Ui.Icon(VolumeIcon, 18, Ui.Brush("Text"), 1.7);
        var volume = RoundButton(null, "Couper le son (M)", ToggleMute, _volumeIcon);
        volume.Margin = new Thickness(12, 0, 0, 0);

        var controls = new Grid { Margin = new Thickness(0, 14, 0, 0) };
        controls.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        controls.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        controls.ColumnDefinitions.Add(new ColumnDefinition());
        controls.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        controls.Children.Add(playButton);
        SetColumn(_time, 1); controls.Children.Add(_time);
        SetColumn(_seek, 2); controls.Children.Add(_seek);
        SetColumn(volume, 3); controls.Children.Add(volume);

        // ---- actions ----
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        var folder = Ui.Button("Afficher dans le dossier", "GhostButton", () => Process.Start("explorer.exe", $"/select,\"{item.Path}\""), "M3,7 L9,7 L11,9 L21,9 L21,19 L3,19 Z");
        var copy = Ui.Button("Copier", "GhostButton", CopyFile, "M8,8 L19,8 L19,20 L8,20 Z M5,16 L5,4 L15,4");
        copy.ToolTip = "Copie la vidéo pour la coller dans Discord, un dossier…";
        copy.Margin = new Thickness(10, 0, 0, 0);
        var delete = Ui.Button("Supprimer", "GhostButton", Delete, "M5,7 L19,7 M10,7 L10,4.5 L14,4.5 L14,7 M7,7 L8,20 L16,20 L17,7");
        delete.Margin = new Thickness(10, 0, 0, 0);
        delete.Foreground = Ui.Brush("Rec");
        ((Path)((ContentControl)((StackPanel)delete.Content).Children[0]).Content).Stroke = Ui.Brush("Rec");
        actions.Children.Add(folder);
        actions.Children.Add(copy);
        actions.Children.Add(delete);

        var body = new StackPanel();
        body.Children.Add(header);
        body.Children.Add(_video);
        body.Children.Add(controls);
        body.Children.Add(actions);

        _panel.Child = body;
        _panel.Background = Ui.Brush("Surface");
        _panel.BorderBrush = Ui.Brush("Line");
        _panel.BorderThickness = new Thickness(1);
        _panel.CornerRadius = new CornerRadius(18);
        _panel.Padding = new Thickness(18, 14, 18, 18);
        _panel.Margin = new Thickness(48, 36, 48, 36);
        _panel.MaxWidth = 980;
        _panel.VerticalAlignment = VerticalAlignment.Center;
        _panel.Effect = new DropShadowEffect { BlurRadius = 40, ShadowDepth = 10, Opacity = 0.5, Color = Colors.Black };
        _panel.RenderTransformOrigin = new Point(0.5, 0.5);
        _panel.RenderTransform = _panelScale;
        _panel.Opacity = 0;
        _panel.MouseLeftButtonUp += (_, e) => e.Handled = true; // clicks inside don't close
        Children.Add(_panel);

        // keep the whole panel on screen in small windows (16:9 video + header + controls)
        SizeChanged += (_, e) => _panel.MaxWidth = Math.Clamp((e.NewSize.Height - 72 - 200) * 16 / 9 + 38, 360, 980);
        KeyDown += OnKey;
        Loaded += (_, _) =>
        {
            Keyboard.Focus(this);
            var spring = new BackEase { Amplitude = 0.25, EasingMode = EasingMode.EaseOut };
            Ui.Animate(_scrim, OpacityProperty, 1, 220);
            Ui.Animate(_panel, OpacityProperty, 1, 240);
            Ui.Animate(_panelScale, ScaleTransform.ScaleXProperty, 1, 380, spring);
            Ui.Animate(_panelScale, ScaleTransform.ScaleYProperty, 1, 380, spring);
            CompositionTarget.Rendering += OnFrame;
            Play();
        };
        Unloaded += (_, _) => CompositionTarget.Rendering -= OnFrame;
    }

    // ---------------- playback ----------------

    private void Toggle() { if (_playing) Pause(); else Play(); }

    private void Play()
    {
        if (_closing) return;
        _media.Play();
        _playing = true;
        _playIcon.Data = Geometry.Parse(PauseIcon);
        _playIcon.Fill = null;
        _playIcon.Margin = new Thickness(0);
        var st = (ScaleTransform)_bigPlay.RenderTransform;
        Ui.Animate(_bigPlay, OpacityProperty, 0, 180);
        Ui.Animate(st, ScaleTransform.ScaleXProperty, 1.4, 260);
        Ui.Animate(st, ScaleTransform.ScaleYProperty, 1.4, 260);
    }

    private void Pause()
    {
        _media.Pause();
        _playing = false;
        _playIcon.Data = Geometry.Parse(PlayIcon);
        _playIcon.Fill = Ui.Brush("OnAccent");
        _playIcon.Margin = new Thickness(3, 0, 0, 0);
        var st = (ScaleTransform)_bigPlay.RenderTransform;
        Ui.Animate(_bigPlay, OpacityProperty, 1, 180);
        Ui.Animate(st, ScaleTransform.ScaleXProperty, 1, 300, Ui.Back, 0, 0.7);
        Ui.Animate(st, ScaleTransform.ScaleYProperty, 1, 300, Ui.Back, 0, 0.7);
    }

    private void SeekBy(double seconds)
    {
        if (!_opened) return;
        var p = _media.Position + TimeSpan.FromSeconds(seconds);
        if (p < TimeSpan.Zero) p = TimeSpan.Zero;
        if (_duration > TimeSpan.Zero && p > _duration) p = _duration;
        _media.Position = p;
        UpdateProgress();
    }

    private void SeekTo(double x)
    {
        if (!_opened || _duration <= TimeSpan.Zero) return;
        double r = Math.Clamp(x / Math.Max(1, _seek.ActualWidth), 0, 1);
        _media.Position = TimeSpan.FromSeconds(_duration.TotalSeconds * r);
        UpdateProgress(r);
    }

    private void ToggleMute()
    {
        _muted = !_muted;
        _media.IsMuted = _muted;
        _volumeIcon.Data = Geometry.Parse(_muted ? MuteIcon : VolumeIcon);
    }

    /// <summary>Progress follows the screen's refresh rate while the preview is open.</summary>
    private void OnFrame(object? sender, EventArgs e)
    {
        if (_playing && !_dragging && _opened) UpdateProgress();
    }

    private void UpdateProgress(double? ratio = null)
    {
        double r = ratio ?? (_duration > TimeSpan.Zero ? Math.Clamp(_media.Position.TotalSeconds / _duration.TotalSeconds, 0, 1) : 0);
        double w = _seek.ActualWidth * r;
        _seekFill.Width = w;
        _knobMove.X = w;
        UpdateTime();
    }

    private void UpdateTime()
    {
        if (!_opened) { _time.Text = "0:00 / …"; return; }
        _time.Text = $"{Format(_media.Position)} / {Format(_duration)}";
    }

    private static string Format(TimeSpan t) => t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : $"{(int)t.TotalMinutes}:{t.Seconds:00}";

    private void Knob(double scale)
    {
        Ui.Animate(_knobScale, ScaleTransform.ScaleXProperty, scale, 180, Ui.Back);
        Ui.Animate(_knobScale, ScaleTransform.ScaleYProperty, scale, 180, Ui.Back);
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape: Close(); break;
            case Key.Space: case Key.K: Toggle(); break;
            case Key.Left: case Key.J: SeekBy(-5); break;
            case Key.Right: case Key.L: SeekBy(5); break;
            case Key.M: ToggleMute(); break;
            default: return;
        }
        e.Handled = true;
    }

    // ---------------- actions ----------------

    private void CopyFile()
    {
        try
        {
            var files = new System.Collections.Specialized.StringCollection { _item.Path };
            Clipboard.SetFileDropList(files);
            if (Window.GetWindow(this) is MainWindow mw) mw.ShowToast("Vidéo copiée : colle-la où tu veux (Ctrl + V)", true);
        }
        catch (Exception ex) { Log.Write("Copy clip: " + ex.Message); }
    }

    private void Delete()
    {
        Release();
        // let the player let go of the file, then send it to the recycle bin
        var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        int tries = 0;
        t.Tick += (_, _) =>
        {
            try
            {
                ClipLibrary.Delete(_item);
                t.Stop();
                Close();
            }
            catch (Exception ex)
            {
                if (++tries < 5) return;
                t.Stop();
                Log.Write("Delete from preview: " + ex.Message);
                Close();
            }
        };
        t.Start();
    }

    private void Release()
    {
        CompositionTarget.Rendering -= OnFrame;
        try { _media.Stop(); _media.Close(); _media.Source = null; } catch { }
        _playing = false;
    }

    public void Close()
    {
        if (_closing) return;
        _closing = true;
        Release();
        IsHitTestVisible = false;
        Ui.Animate(_panelScale, ScaleTransform.ScaleXProperty, 0.96, 180);
        Ui.Animate(_panelScale, ScaleTransform.ScaleYProperty, 0.96, 180);
        Ui.Animate(_panel, OpacityProperty, 0, 180);
        Ui.Animate(_scrim, OpacityProperty, 0, 220, done: () => Closed?.Invoke());
    }

    private static Border RoundButton(string? icon, string tip, Action action, Path? custom = null)
    {
        var hover = new Border { CornerRadius = new CornerRadius(18), Background = Brushes.White, Opacity = 0 };
        var g = new Grid { Width = 36, Height = 36 };
        g.Children.Add(hover);
        g.Children.Add(custom ?? Ui.Icon(icon!, 16, Ui.Brush("Text"), 1.9));
        var b = new Border { Child = g, Cursor = Cursors.Hand, ToolTip = tip, Background = Brushes.Transparent, VerticalAlignment = VerticalAlignment.Center };
        b.MouseEnter += (_, _) => Ui.Animate(hover, OpacityProperty, 0.08, 150);
        b.MouseLeave += (_, _) => Ui.Animate(hover, OpacityProperty, 0, 220);
        b.MouseLeftButtonUp += (_, e) => { e.Handled = true; Sounds.Play(Sfx.Click); action(); };
        return b;
    }
}
