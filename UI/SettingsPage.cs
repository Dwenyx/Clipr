using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Path = System.Windows.Shapes.Path;

namespace Clipr.UI;

/// <summary>Settings on one scrolling page, the essentials first; rarely used options are folded away. Changes apply instantly.</summary>
public sealed class SettingsPage : UserControl
{
    private static readonly int[] Durations = { 15, 30, 60, 120, 300 };
    private static readonly int[] FpsOptions = { 30, 60, 120, 144 };

    // simple line icons (24×24)
    private const string IcClock = "M12,3 A9,9 0 1 1 11.99,3 Z M12,7 L12,12 L15.5,14";
    private const string IcFilm = "M4,5 L20,5 L20,19 L4,19 Z M8,5 L8,19 M16,5 L16,19 M4,9.5 L8,9.5 M4,14.5 L8,14.5 M16,9.5 L20,9.5 M16,14.5 L20,14.5";
    private const string IcSparkle = "M12,3 L13.8,10.2 L21,12 L13.8,13.8 L12,21 L10.2,13.8 L3,12 L10.2,10.2 Z";
    private const string IcSpeaker = "M4,9.5 L8,9.5 L12.5,6 L12.5,18 L8,14.5 L4,14.5 Z M16,9 A4,4 0 0 1 16,15 M18.5,6.5 A7.5,7.5 0 0 1 18.5,17.5";
    private const string IcKeyboard = "M3,7 L21,7 L21,17 L3,17 Z M7,10.5 L7.1,10.5 M10.5,10.5 L10.6,10.5 M14,10.5 L14.1,10.5 M17.5,10.5 L17.6,10.5 M8,14 L16,14";
    private const string IcRecord = "M12,3 A9,9 0 1 1 11.99,3 Z M12,8.5 A3.5,3.5 0 1 1 11.99,8.5 Z";
    private const string IcPalette = "M12,3 A9,9 0 1 0 12,21 C13.5,21 14,20 13.5,18.8 C13,17.6 13.8,16.5 15,16.5 L17,16.5 A4,4 0 0 0 21,12.5 A9,9 0 0 0 12,3 Z M7.5,11.5 L7.6,11.5 M10,7.5 L10.1,7.5 M14.5,7.5 L14.6,7.5";
    private const string IcWindow = "M4,5 L20,5 L20,19 L4,19 Z M9,5 L9,19";
    private const string IcWave = "M4,12 C7,4 9,4 12,12 C15,20 17,20 20,12";
    private const string IcCursor = "M6,3 L6,18 L10,14.5 L12.8,20.5 L15,19.5 L12.3,13.6 L17.5,13.6 Z";
    private const string IcCheck = "M5,12.5 L10,17 L19,7";
    private const string IcScreen = "M3,5 L21,5 L21,16 L3,16 Z M9,20 L15,20 M12,16 L12,20";
    private const string IcBubble = "M4,5 L20,5 L20,15 L13,15 L9,19 L9,15 L4,15 Z";
    private const string IcStart = "M4,6 L11,5 L11,11.5 L4,11.5 Z M13,4.8 L20,4 L20,11.5 L13,11.5 Z M4,13 L11,13 L11,19 L4,18 Z M13,13 L20,13 L20,20 L13,19.2 Z";
    private const string IcChip = "M7,7 L17,7 L17,17 L7,17 Z M10,4 L10,7 M14,4 L14,7 M10,17 L10,20 M14,17 L14,20 M4,10 L7,10 M4,14 L7,14 M17,10 L20,10 M17,14 L20,14";
    private const string IcFolder = "M3,7 L9,7 L11,9 L21,9 L21,19 L3,19 Z";

    private readonly ClipService _svc;
    private Settings _s;
    private readonly TextBlock _folderText = Ui.Text("", "Body");
    private readonly TextBlock _folderInfo = Ui.Text("", "Sub", 12.5);
    private readonly TextBlock _encoderText = Ui.Text("", "Sub", 12.5);
    private readonly TextBlock _qualityInfo = Ui.Text("", "Sub", 12.5);
    private readonly Segmented _dur;
    private HotkeyBox? _capturing;

    public SettingsPage(ClipService svc)
    {
        _svc = svc;
        _s = svc.Settings.Clone();
        var root = new StackPanel { Margin = new Thickness(0, 0, 8, 10) };
        root.Children.Add(Ui.Text("Paramètres", "H1"));
        var intro = Ui.Text("Tout est enregistré automatiquement.", "Sub", 14);
        intro.Margin = new Thickness(0, 4, 0, 24);
        root.Children.Add(intro);

        // --- Capture ---
        var cap = Section(root, "CAPTURE");
        _dur = new Segmented(new[] { "15 s", "30 s", "1 min", "2 min", "5 min" }, Math.Max(0, Array.IndexOf(Durations, _s.ClipSeconds)));
        _dur.SelectionChanged += i => Change(s => s.ClipSeconds = Durations[i]);
        Row(cap, IcClock, "Durée d'un clip", "Ce qui est sauvé d'une touche.", _dur);
        var fps = new Segmented(FpsOptions.Select(f => $"{f}"), Math.Max(0, Array.IndexOf(FpsOptions, _s.Fps)));
        fps.SelectionChanged += i => Change(s => s.Fps = FpsOptions[i]);
        Row(cap, IcFilm, "Images par seconde", "120 / 144 : ultra fluide, pour les écrans rapides.", fps);
        var q = new Segmented(new[] { "Faible", "Moyenne", "Haute" }, (int)_s.Quality);
        q.SelectionChanged += i => Change(s => s.Quality = (Quality)i);
        Row(cap, IcSparkle, "Qualité", null, q, extra: _qualityInfo);
        Row(cap, IcSpeaker, "Son du PC", "Le jeu, Discord, la musique…", Switch(_s.RecordSystemAudio, v => Change(s => s.RecordSystemAudio = v)), last: true);
        UpdateQualityInfo();

        // --- Where videos go ---
        var where = Section(root, "EMPLACEMENT DES VIDÉOS");
        _folderText.TextTrimming = TextTrimming.CharacterEllipsis;
        _folderText.TextWrapping = TextWrapping.NoWrap;
        _folderText.FontWeight = FontWeights.SemiBold;
        var ftexts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 16, 0) };
        ftexts.Children.Add(_folderText);
        _folderInfo.Margin = new Thickness(0, 3, 0, 0);
        ftexts.Children.Add(_folderInfo);
        var open = Ui.Button("Ouvrir", "GhostButton", OpenFolder);
        var change = Ui.Button("Changer…", "PrimaryButton", PickFolder);
        change.Padding = new Thickness(16, 8, 16, 8);
        change.FontSize = 13;
        change.Margin = new Thickness(8, 0, 0, 0);
        var fbuttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        fbuttons.Children.Add(open);
        fbuttons.Children.Add(change);
        var fgrid = new Grid { Margin = new Thickness(0, 14, 0, 14) };
        fgrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        fgrid.ColumnDefinitions.Add(new ColumnDefinition());
        fgrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        fgrid.Children.Add(Badge(IcFolder));
        Grid.SetColumn(ftexts, 1); fgrid.Children.Add(ftexts);
        Grid.SetColumn(fbuttons, 2); fgrid.Children.Add(fbuttons);
        where.Children.Add(fgrid);
        UpdateFolder();

        // --- Shortcuts ---
        var sc = Section(root, "RACCOURCIS");
        Row(sc, IcKeyboard, "Sauver un clip", null, new HotkeyBox(this, () => _s.Hotkey, k => _s.Hotkey = k));
        Row(sc, IcRecord, "Enregistrement libre", null, new HotkeyBox(this, () => _s.RecordHotkey, k => _s.RecordHotkey = k));
        Row(sc, ClipCard.ShotIcon, "Capture d'écran", null, new HotkeyBox(this, () => _s.ShotHotkey, k => _s.ShotHotkey = k), last: true);

        // --- Appearance ---
        var look = Section(root, "APPARENCE");
        var swatches = new SwatchPicker(Theme.Accents, _s.AccentHex);
        swatches.Picked += hex => ChangeTheme(s => s.AccentHex = hex);
        Row(look, IcPalette, "Couleur", null, swatches);
        var themes = new ThemePicker(Theme.Themes, _s.Theme);
        themes.Picked += name => ChangeTheme(s => s.Theme = name);
        Row(look, IcWindow, "Fond", null, new Border(), last: true);
        themes.Margin = new Thickness(46, 0, 0, 14);
        look.Children.Add(themes);
        Separator(look);
        Row(look, IcWave, "Animations", null, Switch(_s.Animations, v =>
        {
            Ui.AnimationsEnabled = v;
            Change(s => s.Animations = v);
        }), last: true);

        // --- Sounds ---
        var snd = Section(root, "SONS");
        Row(snd, IcCheck, "Sons", "Seulement pour un clip, une capture, le début et la fin d'un enregistrement.",
            Switch(_s.PlaySound, v => Change(s => s.PlaySound = v)));
        var packs = Sounds.Styles;
        var pack = new Segmented(packs, Math.Max(0, Array.IndexOf(packs, _s.SoundPack)));
        pack.SelectionChanged += i => { Change(s => s.SoundPack = packs[i]); PlayDemo(); };
        Row(snd, IcWave, "Style", "Choisis-en un pour l'écouter.", pack);
        var vol = new VolumeSlider(_s.SoundVolume);
        vol.Committed += v => { Change(s => s.SoundVolume = v); Sounds.Play(Sfx.Clip); };
        Row(snd, IcSpeaker, "Volume", null, vol, last: true);

        // --- More (folded) ---
        var more = new StackPanel();
        var screens = System.Windows.Forms.Screen.AllScreens;
        if (screens.Length > 1)
        {
            var mon = new Segmented(screens.Select((sc2, i) => $"Écran {i + 1}{(sc2.Primary ? " ★" : "")}"), Math.Min(_s.MonitorIndex, screens.Length - 1));
            mon.SelectionChanged += i => Change(s => s.MonitorIndex = i);
            Row(more, IcScreen, "Écran filmé", "★ = écran principal.", mon);
        }
        Row(more, IcBubble, "Notification à l'écran", "Petite carte en bas à droite, même en jeu.", Switch(_s.ShowOverlay, v => Change(s => s.ShowOverlay = v)));
        Row(more, IcStart, "Lancer avec Windows", "Clipr démarre discrètement près de l'horloge.",
            Switch(Settings.StartWithWindows, v => { try { Settings.StartWithWindows = v; } catch (Exception ex) { Log.Write(ex.Message); } }));
        _encoderText.Text = Ffmpeg.FriendlyName(_s.Encoder);
        Row(more, IcChip, "Encodage vidéo", null, Ui.Button("Redétecter", "GhostButton", () =>
        {
            _svc.ApplySettings(_svc.Settings.Clone(), redetect: true);
            _s = _svc.Settings.Clone();
            _encoderText.Text = "Détection en cours…";
        }), last: true, extra: _encoderText);
        root.Children.Add(Foldable("PLUS D'OPTIONS", more));

        Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        int k = 0;
        foreach (FrameworkElement child in root.Children) Ui.Enter(child, Math.Min(k++, 8) * 40);
        _svc.StateChanged += OnState;
        _svc.SettingsChanged += OnSettingsChanged;
        ClipLibrary.Deleted += OnClipsChanged;
        ClipLibrary.Changed += UpdateFolder;
        _svc.ClipSaved += OnClipSaved;
    }

    public void Detach()
    {
        _svc.StateChanged -= OnState;
        _svc.SettingsChanged -= OnSettingsChanged;
        ClipLibrary.Deleted -= OnClipsChanged;
        ClipLibrary.Changed -= UpdateFolder;
        _svc.ClipSaved -= OnClipSaved;
    }

    private void OnClipSaved(string path, bool rec) => UpdateFolder();
    private void OnClipsChanged(string path) => UpdateFolder();

    private void OnState()
    {
        if (!string.IsNullOrEmpty(_svc.Settings.Encoder))
        {
            _encoderText.Text = Ffmpeg.FriendlyName(_svc.Settings.Encoder);
            _s.Encoder = _svc.Settings.Encoder;
        }
    }

    /// <summary>Another page (Home) changed a setting: show it here too.</summary>
    private void OnSettingsChanged()
    {
        _s = _svc.Settings.Clone();
        _dur.SetSelected(Math.Max(0, Array.IndexOf(Durations, _s.ClipSeconds)));
        UpdateQualityInfo();
    }

    /// <summary>Plays the style's sounds one after the other: clip, start, stop, screenshot.</summary>
    private System.Windows.Threading.DispatcherTimer? _demo;
    private void PlayDemo()
    {
        _demo?.Stop();
        var order = new[] { Sfx.Clip, Sfx.RecStart, Sfx.RecStop, Sfx.Shot };
        int i = 0;
        bool was = Sounds.SaveEnabled;
        Sounds.SaveEnabled = true;
        Sounds.Play(order[i++]);
        _demo = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(650) };
        _demo.Tick += (_, _) =>
        {
            Sounds.Play(order[i++]);
            if (i < order.Length) return;
            _demo!.Stop();
            Sounds.SaveEnabled = _svc.Settings.PlaySound;
        };
        _demo.Start();
        if (!was) Sounds.SaveEnabled = true;
    }

    private void Change(Action<Settings> edit)
    {
        _s = _svc.Settings.Clone();
        edit(_s);
        _svc.ApplySettings(_s.Clone());
    }

    /// <summary>Colors change live: the shared brushes glide to the new palette, nothing is rebuilt.</summary>
    private void ChangeTheme(Action<Settings> edit)
    {
        Change(edit);
        Theme.Apply(_svc.Settings, animate: true);
    }

    private void UpdateQualityInfo()
    {
        var (target, max, _) = ReplayBuffer.RateFor(_s.Quality, _s.Fps);
        double typicalClip = (target + 128) * (double)_s.ClipSeconds / 8 / 1000;
        double maxMin = (max + 128) * 60.0 / 8 / 1000;
        string len = _s.ClipSeconds < 60 ? $"{_s.ClipSeconds} s" : $"{_s.ClipSeconds / 60} min";
        string what = _s.Quality switch
        {
            Quality.Faible => "Léger, parfait pour Discord.",
            Quality.Haute => "Le plus net, idéal pour YouTube.",
            _ => "Le bon équilibre.",
        };
        _qualityInfo.Text = $"{what} Un clip de {len} ≈ {Math.Max(1, typicalClip):0} Mo (au plus {maxMin:0} Mo par minute d'action).";
    }

    private void UpdateFolder()
    {
        _folderText.Text = _svc.Settings.OutputFolder;
        _folderText.ToolTip = _svc.Settings.OutputFolder;
        try
        {
            var clips = ClipLibrary.ListAll(_svc.Settings.OutputFolder);
            long bytes = clips.Sum(c => c.SizeBytes);
            string size = bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):0.0} Go" : $"{bytes / (double)(1 << 20):0} Mo";
            _folderInfo.Text = clips.Count == 0 ? "Aucune vidéo pour l'instant" : $"{clips.Count} vidéo{(clips.Count > 1 ? "s" : "")} · {size}";
        }
        catch { _folderInfo.Text = ""; }
    }

    private void OpenFolder()
    {
        try
        {
            Directory.CreateDirectory(_svc.Settings.OutputFolder);
            Process.Start("explorer.exe", $"\"{_svc.Settings.OutputFolder}\"");
        }
        catch (Exception ex) { Log.Write("Open folder: " + ex.Message); }
    }

    private void PickFolder()
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { InitialDirectory = _svc.Settings.OutputFolder, Title = "Où ranger tes vidéos ?" };
        if (dlg.ShowDialog(Window.GetWindow(this)) == true)
        {
            Change(s => s.OutputFolder = dlg.FolderName);
            UpdateFolder();
            Ui.Pop(_folderText, 1.04);
        }
    }

    // ---------------- building blocks ----------------

    private static CheckBox Switch(bool value, Action<bool> changed)
    {
        var c = new CheckBox { Style = Ui.Style("Switch"), IsChecked = value, VerticalAlignment = VerticalAlignment.Center };
        c.Checked += (_, _) => { changed(true); };
        c.Unchecked += (_, _) => { changed(false); };
        return c;
    }

    private static Grid Badge(string icon)
    {
        var g = new Grid { Width = 34, Height = 34, VerticalAlignment = VerticalAlignment.Center };
        g.Children.Add(new Border { CornerRadius = new CornerRadius(10), Background = Ui.Brush("Accent"), Opacity = 0.14 });
        g.Children.Add(Ui.Icon(icon, 17, Ui.Brush("Accent"), 1.8));
        return g;
    }

    private static StackPanel Section(StackPanel root, string title)
    {
        var wrap = new StackPanel { Margin = new Thickness(0, 0, 0, 22) };
        wrap.Children.Add(Ui.Text(title, "H2"));
        var rows = new StackPanel();
        wrap.Children.Add(Ui.Card(rows, new Thickness(20, 4, 20, 4)));
        root.Children.Add(wrap);
        return rows;
    }

    /// <summary>A section folded by default: a click on its header opens it.</summary>
    private static FrameworkElement Foldable(string title, StackPanel rows)
    {
        var wrap = new StackPanel { Margin = new Thickness(0, 0, 0, 22) };
        var chevron = Ui.Icon("M9,6 L15,12 L9,18", 12, Ui.Brush("SubText"), 2);
        chevron.RenderTransformOrigin = new Point(0.5, 0.5);
        var rot = new RotateTransform(0);
        chevron.RenderTransform = rot;
        chevron.Margin = new Thickness(2, 0, 8, 10);
        var h = Ui.Text(title, "H2");
        h.Margin = new Thickness(0, 0, 0, 10);
        var head = new StackPanel { Orientation = Orientation.Horizontal, Cursor = Cursors.Hand, Background = Brushes.Transparent };
        head.Children.Add(chevron);
        head.Children.Add(h);
        var card = Ui.Card(rows, new Thickness(20, 4, 20, 4));
        card.Visibility = Visibility.Collapsed;
        head.MouseLeftButtonUp += (_, _) =>
        {
           
            bool open = card.Visibility != Visibility.Visible;
            card.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            Ui.Animate(rot, RotateTransform.AngleProperty, open ? 90 : 0, 260, Ui.Back);
            if (open) Ui.Enter(card, 0, 10, 300);
        };
        wrap.Children.Add(head);
        wrap.Children.Add(card);
        return wrap;
    }

    private static void Separator(StackPanel rows) => rows.Children.Add(new Border { Height = 1, Background = Ui.Brush("Line"), Margin = new Thickness(46, 0, 0, 0) });

    private static void Row(StackPanel rows, string icon, string label, string? hint, FrameworkElement control, bool last = false, FrameworkElement? extra = null)
    {
        var grid = new Grid { Margin = new Thickness(0, 11, 0, 11) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(Badge(icon));
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 20, 0) };
        texts.Children.Add(Ui.Text(label, "Body"));
        if (hint != null)
        {
            var h = Ui.Text(hint, "Sub", 12.5);
            h.Margin = new Thickness(0, 2, 0, 0);
            texts.Children.Add(h);
        }
        if (extra != null) { extra.Margin = new Thickness(0, 2, 0, 0); texts.Children.Add(extra); }
        Grid.SetColumn(texts, 1);
        grid.Children.Add(texts);
        control.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(control, 2);
        grid.Children.Add(control);
        rows.Children.Add(grid);
        if (!last) Separator(rows);
    }

    /// <summary>Click, then press a key combination.</summary>
    private sealed class HotkeyBox : Border
    {
        private readonly SettingsPage _page;
        private readonly Func<Keys> _get;
        private readonly Action<Keys> _set;
        private readonly TextBlock _text = new() { FontSize = 14, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
        private bool _active;

        public HotkeyBox(SettingsPage page, Func<Keys> get, Action<Keys> set)
        {
            _page = page; _get = get; _set = set;
            Background = Ui.Brush("Surface2");
            CornerRadius = new CornerRadius(10);
            Padding = new Thickness(16, 9, 16, 9);
            Cursor = Cursors.Hand;
            Focusable = true;
            MinWidth = 160;
            BorderThickness = new Thickness(1.5);
            BorderBrush = Brushes.Transparent;
            Child = _text;
            _text.Foreground = Ui.Brush("Text");
            Show();
            MouseLeftButtonUp += (_, _) => Begin();
            KeyDown += OnKey;
            LostKeyboardFocus += (_, _) => End();
        }

        private void Show() => _text.Text = Settings.HotkeyToText(_get());

        private void Begin()
        {
            _page._capturing?.End();
            _page._capturing = this;
           
            _active = true;
            _page._svc.SuspendHotkey();
            Focus();
            Keyboard.Focus(this);
            BorderBrush = Ui.Brush("Accent");
            _text.Text = "Appuie sur une touche…";
            _text.Foreground = Ui.Brush("SubText");
        }

        private void End()
        {
            if (!_active) return;
            _active = false;
            if (_page._capturing == this) _page._capturing = null;
            BorderBrush = Brushes.Transparent;
            _text.Foreground = Ui.Brush("Text");
            Show();
            _page._svc.RegisterHotkey();
        }

        private void OnKey(object sender, KeyEventArgs e)
        {
            if (!_active) return;
            e.Handled = true;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Escape) { End(); return; }
            if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
                return;
            var mods = Keyboard.Modifiers;
            bool fKey = key is >= Key.F1 and <= Key.F24;
            if (mods == ModifierKeys.None && !fKey && key is not (Key.Pause or Key.Scroll or Key.PrintScreen or Key.Insert))
            {
                _text.Text = "Ajoute Ctrl, Alt ou Maj";
                return;
            }
            var k = (Keys)KeyInterop.VirtualKeyFromKey(key);
            if (mods.HasFlag(ModifierKeys.Control)) k |= Keys.Control;
            if (mods.HasFlag(ModifierKeys.Alt)) k |= Keys.Alt;
            if (mods.HasFlag(ModifierKeys.Shift)) k |= Keys.Shift;
            _set(k);
            _page._svc.ApplySettings(_page._s.Clone());
           
            End();
            Ui.Pop(this, 1.08);
            Keyboard.ClearFocus();
        }
    }
}
