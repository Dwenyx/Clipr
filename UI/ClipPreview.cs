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
/// In-app video preview, shown over the main window: play/pause, seek, volume, full screen,
/// rename, favorite, copy, open folder, delete.
/// Space = play/pause, ←/→ = 5 s, M = mute, F / double-click = full screen, Esc = back / close.
/// </summary>
public sealed class ClipPreview : Grid
{
    private const string PlayIcon = "M8,5.5 L18,12 L8,18.5 Z";
    private const string PauseIcon = "M9,6 L9,18 M15,6 L15,18";
    private const string VolumeIcon = "M4,9.5 L8,9.5 L12.5,6 L12.5,18 L8,14.5 L4,14.5 Z M16,9 A4,4 0 0 1 16,15 M18.5,6.5 A7.5,7.5 0 0 1 18.5,17.5";
    private const string MuteIcon = "M4,9.5 L8,9.5 L12.5,6 L12.5,18 L8,14.5 L4,14.5 Z M16,9.5 L21,14.5 M21,9.5 L16,14.5";
    private const string FullIcon = "M4,9 L4,4 L9,4 M15,4 L20,4 L20,9 M20,15 L20,20 L15,20 M9,20 L4,20 L4,15";
    private const string ExitFullIcon = "M9,4 L9,9 L4,9 M15,4 L15,9 L20,9 M20,15 L15,15 L15,20 M9,20 L9,15 L4,15";
    private const string PencilIcon = "M4,20 L8,19 L19,8 L16,5 L5,16 Z M14,7 L17,10";
    public const string StarIcon = "M12,3.5 L14.6,9 L20.5,9.6 L16,13.6 L17.3,19.5 L12,16.4 L6.7,19.5 L8,13.6 L3.5,9.6 L9.4,9 Z";
    public static readonly SolidColorBrush Gold = Frozen(Color.FromRgb(0xFF, 0xC5, 0x3D));

    private static SolidColorBrush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    private ClipItem _item;
    private readonly bool _isImage;
    private readonly MediaElement _media = new()
    {
        LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Close, ScrubbingEnabled = true,
        Stretch = Stretch.Uniform, Volume = 0.85, Opacity = 0,
    };
    private readonly Border _scrim = new() { Background = new SolidColorBrush(Color.FromArgb(0xC8, 0, 0, 0)) };
    private readonly Border _panel = new();
    private readonly StackPanel _body = new();
    private readonly ScaleTransform _panelScale = new(0.94, 0.94);
    private readonly Grid _video = new() { Background = Brushes.Black, Cursor = Cursors.Hand, ClipToBounds = true };
    private readonly Image _thumb = new() { Stretch = Stretch.Uniform };
    private readonly Border _bigPlay = new();
    private readonly Path _playIcon, _volumeIcon, _fullIcon;
    private readonly TextBlock _time = new() { FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, MinWidth = 92 };
    private readonly Grid _seek = new() { Height = 22, Cursor = Cursors.Hand, Background = Brushes.Transparent, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _seekFill = new() { Height = 4, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
    private readonly Ellipse _seekKnob = new() { Width = 14, Height = 14, Fill = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TranslateTransform _knobMove = new();
    private readonly ScaleTransform _knobScale = new(0.8, 0.8);
    private readonly Grid _controls = new() { Margin = new Thickness(0, 14, 0, 0) };

    // title / rename / favorite
    private readonly TextBlock _title = Ui.Text("", "Body", 15);
    private readonly TextBox _titleEdit = new();
    private readonly Path _star;

    // full screen
    private readonly Grid _fsLayer = new() { Background = Brushes.Black, Visibility = Visibility.Collapsed };
    private readonly Border _fsBar = new() { VerticalAlignment = VerticalAlignment.Bottom, Padding = new Thickness(28, 40, 28, 22) };
    private readonly System.Windows.Threading.DispatcherTimer _hideBar = new() { Interval = TimeSpan.FromSeconds(2.5) };
    private bool _fullscreen;

    private bool _playing, _dragging, _muted, _closing, _opened;
    private TimeSpan _duration;
    private DateTime _lastClick;

    public event Action? Closed;

    public ClipPreview(ClipItem item)
    {
        _item = item;
        _isImage = item.IsImage;
        Focusable = true;
        FocusVisualStyle = null;

        // ---- dim background: click outside the panel to close ----
        _scrim.Opacity = 0;
        _scrim.MouseLeftButtonUp += (_, _) => Close();
        Children.Add(_scrim);

        // ---- header: title (click to rename), favorite, close ----
        _title.FontWeight = FontWeights.SemiBold;
        _title.VerticalAlignment = VerticalAlignment.Center;
        _title.TextTrimming = TextTrimming.CharacterEllipsis;
        _title.TextWrapping = TextWrapping.NoWrap;
        _title.MaxWidth = 420;
        _title.Cursor = Cursors.IBeam;
        _title.ToolTip = Lang.T("Clique pour renommer");
        _title.MouseLeftButtonUp += (_, e) => { e.Handled = true; BeginRename(); };
        _titleEdit.Visibility = Visibility.Collapsed;
        _titleEdit.FontSize = 15;
        _titleEdit.FontWeight = FontWeights.SemiBold;
        _titleEdit.MinWidth = 260;
        _titleEdit.Padding = new Thickness(6, 3, 6, 3);
        _titleEdit.Background = Ui.Brush("Surface2");
        _titleEdit.Foreground = Ui.Brush("Text");
        _titleEdit.CaretBrush = Ui.Brush("Accent");
        _titleEdit.BorderBrush = Ui.Brush("Accent");
        _titleEdit.BorderThickness = new Thickness(1.5);
        _titleEdit.SelectionBrush = Ui.Brush("Accent");
        _titleEdit.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { e.Handled = true; CommitRename(); }
            else if (e.Key == Key.Escape) { e.Handled = true; EndRename(); }
        };
        _titleEdit.LostKeyboardFocus += (_, _) => { if (_titleEdit.Visibility == Visibility.Visible) CommitRename(); };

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
        titleRow.Children.Add(_title);
        titleRow.Children.Add(_titleEdit);
        var pencil = Ui.Icon(PencilIcon, 14, Ui.Brush("SubText"), 1.7);
        pencil.Margin = new Thickness(8, 0, 0, 0);
        pencil.VerticalAlignment = VerticalAlignment.Center;
        pencil.Cursor = Cursors.Hand;
        pencil.ToolTip = Lang.T("Renommer");
        pencil.MouseLeftButtonUp += (_, e) => { e.Handled = true; BeginRename(); };
        titleRow.Children.Add(pencil);
        titleRow.Children.Add(meta);

        _star = Ui.Icon(StarIcon, 18, Ui.Brush("SubText"), 1.7);
        var fav = RoundButton(null, "Favori", ToggleFavorite, _star);
        var close = RoundButton("M7,7 L17,17 M17,7 L7,17", Lang.T("Fermer (Échap)"), Close);
        var right = new StackPanel { Orientation = Orientation.Horizontal };
        right.Children.Add(fav);
        right.Children.Add(close);
        DockPanel.SetDock(right, Dock.Right);
        var header = new DockPanel { Margin = new Thickness(2, 0, 0, 12) };
        header.Children.Add(right);
        header.Children.Add(titleRow);
        ShowTitle();
        ShowFavorite(animate: false);

        // ---- video ----
        _thumb.Source = item.Thumb;
        _video.Children.Add(_thumb);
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
            if (_fullscreen) return;
            double h = Math.Round(e.NewSize.Width * 9 / 16);
            if (Math.Abs(_video.Height - h) > 0.5 || double.IsNaN(_video.Height)) _video.Height = h;
            _video.Clip = new RectangleGeometry(new Rect(0, 0, e.NewSize.Width, h), 12, 12);
        };
        _video.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            if ((DateTime.Now - _lastClick).TotalMilliseconds < 300)
            {
                // double-click: undo the first click's play/pause and switch full screen
                _lastClick = DateTime.MinValue;
                Toggle();
                ToggleFullscreen();
                return;
            }
            _lastClick = DateTime.Now;
            Toggle();
        };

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
        if (_isImage)
        {
            _bigPlay.Visibility = Visibility.Collapsed;
            _video.Cursor = Cursors.Arrow;
            _video.ToolTip = Lang.T("Double-clic : plein écran");
            string path = item.Path;
            Task.Run(() => ClipLibrary.Decode(path, 0)).ContinueWith(t =>
            {
                if (t.IsCompletedSuccessfully) Dispatcher.BeginInvoke(() => _thumb.Source = t.Result);
            });
        }
        else _media.Source = new Uri(item.Path);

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

        var track = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Color.FromArgb(0x40, 255, 255, 255)), VerticalAlignment = VerticalAlignment.Center };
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
        BuildTrim();
        _seek.MouseEnter += (_, _) => Knob(1.15);
        _seek.MouseLeave += (_, _) => { if (!_dragging) Knob(0.8); };
        // scrubbing: the video pauses while you slide, the bar follows the mouse at once and the picture
        // catches up a few times per second (one seek at a time), then playback resumes where you let go
        _seek.MouseLeftButtonDown += (_, e) =>
        {
            if (!_opened) return;
            _dragging = true;
            _resumeAfterSeek = _playing;
            if (_playing) { _media.Pause(); _playing = false; }
            _seek.CaptureMouse();
            Knob(1.3);
            SeekTo(e.GetPosition(_seek).X, force: true);
            e.Handled = true;
        };
        _seek.MouseMove += (_, e) => { if (_dragging) SeekTo(e.GetPosition(_seek).X); };
        _seek.MouseLeftButtonUp += (_, e) => { if (_dragging) { EndScrub(e.GetPosition(_seek).X); e.Handled = true; } };
        _seek.LostMouseCapture += (_, _) => { if (_dragging) EndScrub(null); };

        _volumeIcon = Ui.Icon(VolumeIcon, 18, Ui.Brush("Text"), 1.7);
        var volume = RoundButton(null, Lang.T("Couper le son (M)"), ToggleMute, _volumeIcon);
        volume.Margin = new Thickness(12, 0, 0, 0);
        _fullIcon = Ui.Icon(FullIcon, 17, Ui.Brush("Text"), 1.9);
        var full = RoundButton(null, Lang.T("Plein écran (F)"), ToggleFullscreen, _fullIcon);
        full.Margin = new Thickness(4, 0, 0, 0);

        _controls.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _controls.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _controls.ColumnDefinitions.Add(new ColumnDefinition());
        _controls.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _controls.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _controls.Children.Add(playButton);
        SetColumn(_time, 1); _controls.Children.Add(_time);
        SetColumn(_seek, 2); _controls.Children.Add(_seek);
        SetColumn(volume, 3); _controls.Children.Add(volume);
        SetColumn(full, 4); _controls.Children.Add(full);
        if (_isImage)
        {
            // a screenshot has nothing to play: only full screen stays
            playButton.Visibility = _time.Visibility = _seek.Visibility = volume.Visibility = Visibility.Collapsed;
            full.HorizontalAlignment = HorizontalAlignment.Right;
        }

        // ---- actions ----
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        var folder = Ui.Button(Lang.T("Afficher dans le dossier"), "GhostButton", () => Process.Start("explorer.exe", $"/select,\"{_item.Path}\""), "M3,7 L9,7 L11,9 L21,9 L21,19 L3,19 Z");
        var copy = Ui.Button(Lang.T("Copier"), "GhostButton", CopyFile, "M8,8 L19,8 L19,20 L8,20 Z M5,16 L5,4 L15,4");
        copy.ToolTip = _isImage ? Lang.T("Copie l'image pour la coller dans Discord, un dossier…") : Lang.T("Copie la vidéo pour la coller dans Discord, un dossier…");
        copy.Margin = new Thickness(10, 0, 0, 0);
        var delete = Ui.Button(Lang.T("Supprimer"), "GhostButton", Delete, "M5,7 L19,7 M10,7 L10,4.5 L14,4.5 L14,7 M7,7 L8,20 L16,20 L17,7");
        var cut = Ui.Button(Lang.T("Couper"), "GhostButton", ToggleTrim, ScissorsIcon);
        cut.ToolTip = Lang.T("Garde seulement le meilleur passage (C)");
        cut.Margin = new Thickness(10, 0, 0, 0);
        var vertical = Ui.Button(Lang.T("Vertical"), "GhostButton", () => { }, PhoneIcon);
        vertical.ToolTip = Lang.T("Version 9:16 pour TikTok, Shorts et Reels");
        vertical.Margin = new Thickness(10, 0, 0, 0);
        vertical.Click += (_, _) => OpenVerticalMenu(vertical);
        _exportButtons = new[] { cut, vertical };
        if (_isImage) cut.Visibility = vertical.Visibility = Visibility.Collapsed;
        delete.Margin = new Thickness(10, 0, 0, 0);
        delete.Foreground = Ui.Brush("Rec");
        ((Path)((ContentControl)((StackPanel)delete.Content).Children[0]).Content).Stroke = Ui.Brush("Rec");
        actions.Children.Add(folder);
        actions.Children.Add(copy);
        actions.Children.Add(cut);
        actions.Children.Add(vertical);
        actions.Children.Add(delete);

        _body.Children.Add(header);
        _body.Children.Add(_video);
        _body.Children.Add(_controls);
        _body.Children.Add(_trimBar);
        _body.Children.Add(actions);

        _panel.Child = _body;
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

        // ---- full screen layer: video edge to edge, controls fade away when the mouse rests ----
        _fsBar.Background = new LinearGradientBrush(Colors.Transparent, Color.FromArgb(0xC0, 0, 0, 0), 90);
        _fsLayer.Children.Add(_fsBar);
        _fsLayer.MouseMove += (_, _) => ShowBar();
        _hideBar.Tick += (_, _) =>
        {
            _hideBar.Stop();
            if (!_fullscreen || _dragging || _fsBar.IsMouseOver) return;
            Ui.Animate(_fsBar, OpacityProperty, 0, 300);
            _fsLayer.Cursor = Cursors.None;
        };
        Children.Add(_fsLayer);

        // keep the whole panel on screen in small windows (16:9 video + header + controls)
        SizeChanged += (_, e) => _panel.MaxWidth = Math.Clamp((e.NewSize.Height - 72 - 200) * 16 / 9 + 38, 360, 980);
        PreviewKeyDown += OnKey;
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
        if (_closing || _isImage) return;
        if (_trimMode && _duration > TimeSpan.Zero)
        {
            double at = _media.Position.TotalSeconds / _duration.TotalSeconds;
            if (at < _trimA || at >= _trimB - 0.002) _media.Position = TimeSpan.FromSeconds(_trimA * _duration.TotalSeconds);
        }
        _media.Play();
        _playing = true;
        _playIcon.Data = Geometry.Parse(PauseIcon);
        _playIcon.Fill = null;
        _playIcon.Margin = new Thickness(0);
        var st = (ScaleTransform)_bigPlay.RenderTransform;
        Ui.Animate(_bigPlay, OpacityProperty, 0, 180);
        Ui.Animate(st, ScaleTransform.ScaleXProperty, 1.4, 260);
        Ui.Animate(st, ScaleTransform.ScaleYProperty, 1.4, 260);
        if (_fullscreen) ShowBar();
    }

    private void Pause()
    {
        if (_isImage) return;
        _media.Pause();
        _playing = false;
        _playIcon.Data = Geometry.Parse(PlayIcon);
        _playIcon.Fill = Ui.Brush("OnAccent");
        _playIcon.Margin = new Thickness(3, 0, 0, 0);
        var st = (ScaleTransform)_bigPlay.RenderTransform;
        Ui.Animate(_bigPlay, OpacityProperty, 1, 180);
        Ui.Animate(st, ScaleTransform.ScaleXProperty, 1, 300, Ui.Back, 0, 0.7);
        Ui.Animate(st, ScaleTransform.ScaleYProperty, 1, 300, Ui.Back, 0, 0.7);
        if (_fullscreen) ShowBar();
    }

    private void SeekBy(double seconds)
    {
        if (!_opened) return;
        var p = _media.Position + TimeSpan.FromSeconds(seconds);
        if (p < TimeSpan.Zero) p = TimeSpan.Zero;
        if (_duration > TimeSpan.Zero && p > _duration) p = _duration;
        _media.Position = p;
        UpdateProgress(_duration > TimeSpan.Zero ? p.TotalSeconds / _duration.TotalSeconds : 0);
        _holdBarUntil = DateTime.Now.AddMilliseconds(350);
        if (_fullscreen) ShowBar();
    }

    private bool _resumeAfterSeek;
    private double _scrubRatio;
    private DateTime _lastSeek;
    /// <summary>After a seek, Position still reports the old time for a moment: keep showing where the user let go.</summary>
    private DateTime _holdBarUntil;

    private void SeekTo(double x, bool force = false)
    {
        if (!_opened || _duration <= TimeSpan.Zero) return;
        _scrubRatio = Math.Clamp(x / Math.Max(1, _seek.ActualWidth), 0, 1);
        UpdateProgress(_scrubRatio);
        if (force || (DateTime.Now - _lastSeek).TotalMilliseconds > 90)
        {
            _lastSeek = DateTime.Now;
            _media.Position = TimeSpan.FromSeconds(_duration.TotalSeconds * _scrubRatio);
        }
    }

    private void EndScrub(double? x)
    {
        _dragging = false;
        if (_seek.IsMouseCaptured) _seek.ReleaseMouseCapture();
        if (x != null) _scrubRatio = Math.Clamp(x.Value / Math.Max(1, _seek.ActualWidth), 0, 1);
        _media.Position = TimeSpan.FromSeconds(_duration.TotalSeconds * _scrubRatio);
        UpdateProgress(_scrubRatio);
        _holdBarUntil = DateTime.Now.AddMilliseconds(350);
        Knob(_seek.IsMouseOver ? 1.15 : 0.8);
        if (_resumeAfterSeek) Play();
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
        if (_playing && !_dragging && _opened && DateTime.Now > _holdBarUntil) UpdateProgress();
        // while cutting, play the kept part in a loop
        if (_trimMode && _playing && !_dragging && _trimDrag == 0 && _opened && _duration > TimeSpan.Zero &&
            _media.Position.TotalSeconds >= _trimB * _duration.TotalSeconds)
            _media.Position = TimeSpan.FromSeconds(_trimA * _duration.TotalSeconds);
    }

    private void UpdateProgress(double? ratio = null)
    {
        double r = ratio ?? (_duration > TimeSpan.Zero ? Math.Clamp(_media.Position.TotalSeconds / _duration.TotalSeconds, 0, 1) : 0);
        double w = _seek.ActualWidth * r;
        _seekFill.Width = w;
        _knobMove.X = w;
        UpdateTime(ratio);
    }

    private void UpdateTime(double? ratio = null)
    {
        if (!_opened) { _time.Text = "0:00 / …"; return; }
        var at = ratio != null ? TimeSpan.FromSeconds(_duration.TotalSeconds * ratio.Value) : _media.Position;
        _time.Text = $"{Format(at)} / {Format(_duration)}";
    }

    private static string Format(TimeSpan t) => t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : $"{(int)t.TotalMinutes}:{t.Seconds:00}";

    private void Knob(double scale)
    {
        Ui.Animate(_knobScale, ScaleTransform.ScaleXProperty, scale, 180, Ui.Back);
        Ui.Animate(_knobScale, ScaleTransform.ScaleYProperty, scale, 180, Ui.Back);
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.OriginalSource is TextBox) return; // typing a new name
        switch (e.Key)
        {
            case Key.Escape: if (_fullscreen) ToggleFullscreen(); else Close(); break;
            case Key.Space: case Key.K: Toggle(); break;
            case Key.Left: case Key.J: SeekBy(-5); break;
            case Key.Right: case Key.L: SeekBy(5); break;
            case Key.M: ToggleMute(); break;
            case Key.F: ToggleFullscreen(); break;
            case Key.C when !_isImage: ToggleTrim(); break;
            default: return;
        }
        e.Handled = true;
    }

    // ---------------- cut and vertical export ----------------

    private const string ScissorsIcon = "M6,4 A2.6,2.6 0 1 1 5.99,4 Z M6,14.8 A2.6,2.6 0 1 1 5.99,14.8 Z M8.2,8.2 L20,17 M8.2,15.8 L20,7";
    private const string PhoneIcon = "M8,3 L16,3 Q18,3 18,5 L18,19 Q18,21 16,21 L8,21 Q6,21 6,19 L6,5 Q6,3 8,3 Z M10.5,18 L13.5,18";

    private bool _trimMode, _busy;
    private double _trimA, _trimB = 1;
    private int _trimDrag; // 0 none, 1 start handle, 2 end handle
    private readonly Border _dimL = new() { Background = new SolidColorBrush(Color.FromArgb(0xA0, 0, 0, 0)), HorizontalAlignment = HorizontalAlignment.Left, Height = 22, CornerRadius = new CornerRadius(4, 0, 0, 4), IsHitTestVisible = false };
    private readonly Border _dimR = new() { Background = new SolidColorBrush(Color.FromArgb(0xA0, 0, 0, 0)), HorizontalAlignment = HorizontalAlignment.Left, Height = 22, CornerRadius = new CornerRadius(0, 4, 4, 0), IsHitTestVisible = false };
    private readonly Border _hA = new(), _hB = new();
    private readonly Grid _trimBar = new() { Margin = new Thickness(0, 12, 0, 0), Visibility = Visibility.Collapsed };
    private readonly TextBlock _trimText = new() { FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
    private Button[] _exportButtons = Array.Empty<Button>();

    private void BuildTrim()
    {
        foreach (var (h, which) in new[] { (_hA, 1), (_hB, 2) })
        {
            h.Width = 10; h.Height = 26; h.CornerRadius = new CornerRadius(3);
            h.Background = Brushes.White; h.BorderBrush = Ui.Brush("Accent"); h.BorderThickness = new Thickness(2);
            h.HorizontalAlignment = HorizontalAlignment.Left; h.VerticalAlignment = VerticalAlignment.Center;
            h.Cursor = Cursors.SizeWE; h.RenderTransform = new TranslateTransform(); h.Visibility = Visibility.Collapsed;
            h.ToolTip = which == 1 ? Lang.T("Début") : Lang.T("Fin");
            h.Effect = new DropShadowEffect { BlurRadius = 6, ShadowDepth = 1, Opacity = 0.5 };
            h.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                if (!_opened) return;
                _trimDrag = which;
                if (_playing) Pause();
                h.CaptureMouse();
            };
            h.MouseMove += (_, e) =>
            {
                if (_trimDrag != which || _duration <= TimeSpan.Zero) return;
                double r = Math.Clamp(e.GetPosition(_seek).X / Math.Max(1, _seek.ActualWidth), 0, 1);
                double gap = Math.Min(0.5, 1.0 / _duration.TotalSeconds); // at least one second kept
                if (which == 1) _trimA = Math.Min(r, _trimB - gap); else _trimB = Math.Max(r, _trimA + gap);
                LayoutTrim();
                SeekTo((which == 1 ? _trimA : _trimB) * _seek.ActualWidth);
            };
            h.MouseLeftButtonUp += (_, e) => { e.Handled = true; _trimDrag = 0; h.ReleaseMouseCapture(); SeekTo((which == 1 ? _trimA : _trimB) * _seek.ActualWidth, force: true); };
            h.LostMouseCapture += (_, _) => _trimDrag = 0;
        }
        _dimL.Visibility = _dimR.Visibility = Visibility.Collapsed;
        _seek.Children.Add(_dimL);
        _seek.Children.Add(_dimR);
        _seek.Children.Add(_hA);
        _seek.Children.Add(_hB);
        _seek.SizeChanged += (_, _) => LayoutTrim();

        _trimBar.ColumnDefinitions.Add(new ColumnDefinition());
        _trimBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _trimText.Foreground = Ui.Brush("SubText");
        _trimBar.Children.Add(_trimText);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(Ui.Button(Lang.T("Annuler"), "GhostButton", ToggleTrim));
        var save = Ui.Button(Lang.T("Enregistrer la coupe"), "PrimaryButton", SaveTrim, ScissorsIcon);
        save.Margin = new Thickness(10, 0, 0, 0);
        buttons.Children.Add(save);
        Grid.SetColumn(buttons, 1);
        _trimBar.Children.Add(buttons);
    }

    private void LayoutTrim()
    {
        double w = _seek.ActualWidth;
        double xa = w * _trimA, xb = w * _trimB;
        _dimL.Width = Math.Max(0, xa);
        _dimR.Margin = new Thickness(xb, 0, 0, 0);
        _dimR.Width = Math.Max(0, w - xb);
        ((TranslateTransform)_hA.RenderTransform).X = xa - 5;
        ((TranslateTransform)_hB.RenderTransform).X = xb - 5;
        if (_duration > TimeSpan.Zero)
        {
            var a = TimeSpan.FromSeconds(_trimA * _duration.TotalSeconds);
            var b = TimeSpan.FromSeconds(_trimB * _duration.TotalSeconds);
            _trimText.Text = Lang.F("Garde de {0} à {1} ({2}). Glisse les poignées blanches.", Format(a), Format(b), Format(b - a));
        }
    }

    private void ToggleTrim()
    {
        if (_isImage || !_opened) return;
        _trimMode = !_trimMode;
        if (_trimMode) { _trimA = 0; _trimB = 1; }
        var v = _trimMode ? Visibility.Visible : Visibility.Collapsed;
        _hA.Visibility = _hB.Visibility = _dimL.Visibility = _dimR.Visibility = _trimBar.Visibility = v;
        if (_trimMode) { LayoutTrim(); Ui.Enter(_trimBar, 0); }
    }

    private void SaveTrim()
    {
        double d = _duration.TotalSeconds;
        double a = _trimA * d, b = _trimB * d;
        if (_trimA <= 0.001 && _trimB >= 0.999) { ToggleTrim(); return; } // nothing cut
        RunExport(Lang.T("Coupe en cours…"), (ff, enc, clip, pr) => Exporter.Trim(ff, enc, clip, a, b, pr),
            Lang.T("Clip coupé : il est à côté de l'original"));
        ToggleTrim();
    }

    private void OpenVerticalMenu(FrameworkElement anchor)
    {
        if (_busy || !_opened) return;
        var popup = new System.Windows.Controls.Primitives.Popup
        {
            PlacementTarget = anchor, Placement = System.Windows.Controls.Primitives.PlacementMode.Top, VerticalOffset = -6, StaysOpen = false,
            AllowsTransparency = true, PopupAnimation = System.Windows.Controls.Primitives.PopupAnimation.Fade,
        };
        var sp = new StackPanel { Width = 250 };
        void Option(string title, string hint, Exporter.Vertical mode)
        {
            var texts = new StackPanel { Margin = new Thickness(10, 8, 10, 8) };
            texts.Children.Add(Ui.Text(title, "Body", 13.5));
            texts.Children.Add(Ui.Text(hint, "Sub", 12));
            var row = new Border { Child = texts, CornerRadius = new CornerRadius(10), Background = Brushes.Transparent, Cursor = Cursors.Hand };
            row.MouseEnter += (_, _) => row.Background = Ui.Brush("Surface2");
            row.MouseLeave += (_, _) => row.Background = Brushes.Transparent;
            row.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                popup.IsOpen = false;
                double d = _duration.TotalSeconds;
                double a = _trimMode ? _trimA * d : 0, b = _trimMode ? _trimB * d : d;
                RunExport(Lang.T("Export vertical en cours…"), (ff, enc, clip, pr) => Exporter.MakeVertical(ff, enc, clip, a, b, mode, pr),
                    Lang.T("Version verticale prête, à côté de l'original"));
            };
            sp.Children.Add(row);
        }
        Option(Lang.T("Recadrer au centre"), Lang.T("Plein écran sur le téléphone, les côtés sont coupés."), Exporter.Vertical.Crop);
        Option(Lang.T("Image entière"), Lang.T("Toute l'image, sur un fond flou."), Exporter.Vertical.Blur);
        popup.Child = new Border
        {
            Background = Ui.Brush("Surface"), BorderBrush = Ui.Brush("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14),
            Padding = new Thickness(6), Child = sp, Margin = new Thickness(16),
            Effect = new DropShadowEffect { BlurRadius = 20, ShadowDepth = 5, Opacity = 0.5, Color = Colors.Black },
        };
        popup.IsOpen = true;
    }

    /// <summary>
    /// Runs an export in the background with a loading layer over the video (spinning logo, bar and
    /// percentage) until it is done; the new file then shows up in the library next to the clip.
    /// </summary>
    private void RunExport(string busy, Func<string, string, string, IProgress<double>, string> work, string done)
    {
        var svc = ClipService.Current;
        if (_busy || svc?.FfmpegPath == null) return;
        var mw = Window.GetWindow(this) as MainWindow;
        _busy = true;
        if (_playing) Pause();
        foreach (var b in _exportButtons) b.IsEnabled = false;

        // ---- loading layer ----
        var fill = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = Ui.Brush("Accent"), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
        var bar = new Grid { Width = 240, Margin = new Thickness(0, 18, 0, 0) };
        bar.Children.Add(new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Color.FromArgb(0x40, 255, 255, 255)) });
        bar.Children.Add(fill);
        var percent = new TextBlock { Text = "0 %", Foreground = Brushes.White, FontSize = 13, Opacity = 0.75, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0) };
        var title = new TextBlock { Text = busy, Foreground = Brushes.White, FontSize = 15, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 16, 0, 0) };
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        var logo = Ui.Logo(46, spin: true);
        logo.HorizontalAlignment = HorizontalAlignment.Center;
        stack.Children.Add(logo);
        stack.Children.Add(title);
        stack.Children.Add(bar);
        stack.Children.Add(percent);
        var layer = new Border { Background = new SolidColorBrush(Color.FromArgb(0xC8, 0, 0, 0)), Child = stack, Opacity = 0, Cursor = Cursors.Wait };
        layer.MouseLeftButtonUp += (_, e) => e.Handled = true; // no play/pause underneath
        layer.MouseLeftButtonDown += (_, e) => e.Handled = true;
        _video.Children.Add(layer);
        Ui.Animate(layer, OpacityProperty, 1, 200);

        double shown = 0;
        var progress = new Progress<double>(v =>
        {
            if (v < shown) return;
            shown = v;
            Ui.Animate(fill, WidthProperty, 240 * v, 250);
            percent.Text = $"{v * 100:0} %";
        });

        string ff = svc.FfmpegPath, enc = svc.Settings.Encoder, clip = _item.Path;
        Task.Run(() => work(ff, enc, clip, progress)).ContinueWith(t => Dispatcher.BeginInvoke(() =>
        {
            _busy = false;
            foreach (var b in _exportButtons) b.IsEnabled = true;
            if (t.IsFaulted)
            {
                Ui.Animate(layer, OpacityProperty, 0, 200, done: () => _video.Children.Remove(layer));
                mw?.ShowToast(t.Exception!.GetBaseException().Message, false);
                return;
            }
            // finish the bar, show a check for a moment, then fade away
            Ui.Animate(fill, WidthProperty, 240, 200);
            percent.Text = "100 %";
            title.Text = Lang.T("Terminé");
            stack.Children.Remove(logo);
            var check = Ui.Icon("M5,12.5 L10,17 L19,7", 40, Ui.Brush("Accent"), 3);
            check.HorizontalAlignment = HorizontalAlignment.Center;
            stack.Children.Insert(0, check);
            Ui.Pop(check, 1.25);
            Sounds.Play(Sfx.Clip);
            mw?.ShowToast(done, true);
            ClipLibrary.NotifyChanged();
            var wait = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
            wait.Tick += (_, _) =>
            {
                wait.Stop();
                Ui.Animate(layer, OpacityProperty, 0, 250, done: () => _video.Children.Remove(layer));
            };
            wait.Start();
        }));
    }

    // ---------------- full screen ----------------

    private void ToggleFullscreen()
    {
        if (_closing) return;
        var win = Window.GetWindow(this) as MainWindow;
        _fullscreen = !_fullscreen;
        if (_fullscreen)
        {
            _body.Children.Remove(_video);
            _body.Children.Remove(_controls);
            _video.Height = double.NaN;
            _video.Clip = null;
            _fsLayer.Children.Insert(0, _video);
            _controls.Margin = new Thickness(0);
            _fsBar.Child = _controls;
            _panel.Visibility = Visibility.Collapsed;
            _fsLayer.Visibility = Visibility.Visible;
            _fullIcon.Data = Geometry.Parse(ExitFullIcon);
            win?.SetFullscreen(true);
            Ui.Animate(_fsLayer, OpacityProperty, 1, 220, from: 0);
            ShowBar();
        }
        else
        {
            _hideBar.Stop();
            _fsLayer.Cursor = null;
            _fsLayer.Children.Remove(_video);
            _fsBar.Child = null;
            _fsBar.Opacity = 1;
            _controls.Margin = new Thickness(0, 14, 0, 0);
            _body.Children.Insert(1, _video);
            _body.Children.Insert(2, _controls);
            _fsLayer.Visibility = Visibility.Collapsed;
            _panel.Visibility = Visibility.Visible;
            _fullIcon.Data = Geometry.Parse(FullIcon);
            win?.SetFullscreen(false);
            Ui.Animate(_panel, OpacityProperty, 1, 200, from: 0);
        }
        Keyboard.Focus(this);
    }

    private void ShowBar()
    {
        if (!_fullscreen) return;
        _fsLayer.Cursor = null;
        if (_fsBar.Opacity < 1) Ui.Animate(_fsBar, OpacityProperty, 1, 160);
        _hideBar.Stop();
        if (_playing) _hideBar.Start();
    }

    // ---------------- rename / favorite ----------------

    private void ShowTitle() => _title.Text = _item.Title;

    private void BeginRename()
    {
        _titleEdit.Text = _item.HasAutoName ? "" : _item.FileTitle;
        _title.Visibility = Visibility.Collapsed;
        _titleEdit.Visibility = Visibility.Visible;
        _titleEdit.Focus();
        Keyboard.Focus(_titleEdit);
        _titleEdit.SelectAll();
        Ui.Pop(_titleEdit, 1.03);
    }

    private void EndRename()
    {
        _titleEdit.Visibility = Visibility.Collapsed;
        _title.Visibility = Visibility.Visible;
        Keyboard.Focus(this);
    }

    private void CommitRename()
    {
        string wanted = _titleEdit.Text;
        EndRename();
        string clean = ClipLibrary.CleanName(wanted);
        if (clean.Length == 0 || clean == _item.FileTitle) return;
        if (_isImage)
        {
            try
            {
                var to = ClipLibrary.Rename(_item, wanted);
                if (to != null) { var th = _item.Thumb; _item = new ClipItem(new FileInfo(to)) { Thumb = th }; ShowTitle(); Ui.Pop(_title, 1.06); }
            }
            catch (Exception ex) { Log.Write("Rename: " + ex.Message); }
            return;
        }
        // the player holds the file open: let go, rename, then continue where we were
        var pos = _media.Position;
        bool wasPlaying = _playing;
        try { _media.Stop(); _media.Close(); _media.Source = null; } catch { }
        try
        {
            var to = ClipLibrary.Rename(_item, wanted);
            if (to != null)
            {
                var thumb = _item.Thumb; var dur = _item.Duration;
                _item = new ClipItem(new FileInfo(to)) { Thumb = thumb, Duration = dur };
                ShowTitle();
                Ui.Pop(_title, 1.06);
               
            }
        }
        catch (Exception ex)
        {
            Log.Write("Rename: " + ex.Message);
            if (Window.GetWindow(this) is MainWindow mw) mw.ShowToast(Lang.T("Impossible de renommer ce clip"), false);
        }
        _opened = false;
        _media.Source = new Uri(_item.Path);
        _media.Position = pos;
        if (wasPlaying) Play(); else { _media.Play(); _media.Pause(); }
    }

    private void ToggleFavorite()
    {
        ClipLibrary.SetFavorite(_item, !_item.IsFavorite);
        ShowFavorite(animate: true);
    }

    private void ShowFavorite(bool animate)
    {
        bool on = _item.IsFavorite;
        _star.Stroke = on ? Gold : Ui.Brush("SubText");
        _star.Fill = on ? Gold : null;
        if (animate) Ui.Pop(_star, on ? 1.45 : 0.8);
    }

    // ---------------- actions ----------------

    private void CopyFile()
    {
        try
        {
            var files = new System.Collections.Specialized.StringCollection { _item.Path };
            Clipboard.SetFileDropList(files);
            if (Window.GetWindow(this) is MainWindow mw) mw.ShowToast(Lang.T("Vidéo copiée : colle-la où tu veux (Ctrl + V)"), true);
        }
        catch (Exception ex) { Log.Write("Copy clip: " + ex.Message); }
    }

    private void Delete() =>
        MainWindow.ConfirmFrom(this, _item.IsImage ? Lang.T("Supprimer cette capture ?") : Lang.T("Supprimer ce clip ?"),
            Lang.F("« {0} » ira dans la corbeille de Windows.", _item.Title), Lang.T("Supprimer"), DeleteNow);

    private void DeleteNow()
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
        if (_fullscreen) ToggleFullscreen();
        _closing = true;
        _hideBar.Stop();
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
        b.MouseLeftButtonUp += (_, e) => { e.Handled = true; action(); };
        return b;
    }
}
