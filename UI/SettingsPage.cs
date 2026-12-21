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
    private const string IcMic = "M12,3 A3,3 0 0 1 15,6 L15,12 A3,3 0 0 1 9,12 L9,6 A3,3 0 0 1 12,3 Z M5.5,11 A6.5,6.5 0 0 0 18.5,11 M12,17.5 L12,21 M8.5,21 L15.5,21";
    private AudioSource _pc = null!, _mic = null!;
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
    private const string IcGamepad = "M7,8 L17,8 A4.5,4.5 0 0 1 21.5,12.5 L21.5,14 A3.2,3.2 0 0 1 15.8,16 L14.6,14.5 L9.4,14.5 L8.2,16 A3.2,3.2 0 0 1 2.5,14 L2.5,12.5 A4.5,4.5 0 0 1 7,8 Z M7,10.2 L7,13 M5.6,11.6 L8.4,11.6 M16,11 L16.1,11 M18,12.6 L18.1,12.6";
    private const string IcLayers = "M12,4 L21,8.5 L12,13 L3,8.5 Z M3,12.5 L12,17 L21,12.5 M3,16.5 L12,21 L21,16.5";
    private const string IcGlobe = "M12,3 A9,9 0 1 1 11.99,3 Z M3,12 L21,12 M12,3 C8,7 8,17 12,21 C16,17 16,7 12,3 Z";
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
        root.Children.Add(Ui.Text(Lang.T("Paramètres"), "H1"));
        var intro = Ui.Text(Lang.T("Tout est enregistré automatiquement."), "Sub", 14);
        intro.Margin = new Thickness(0, 4, 0, 24);
        root.Children.Add(intro);

        // --- Capture ---
        var cap = Section(root, Lang.T("CAPTURE"));
        _dur = new Segmented(new[] { "15 s", "30 s", "1 min", "2 min", "5 min" }, Math.Max(0, Array.IndexOf(Durations, _s.ClipSeconds)));
        _dur.SelectionChanged += i => Change(s => s.ClipSeconds = Durations[i]);
        Row(cap, IcClock, Lang.T("Durée d'un clip"), Lang.T("Ce qui est sauvé d'une touche."), _dur);
        var fps = new Segmented(FpsOptions.Select(f => $"{f}"), Math.Max(0, Array.IndexOf(FpsOptions, _s.Fps)));
        fps.SelectionChanged += i => Change(s => s.Fps = FpsOptions[i]);
        Row(cap, IcFilm, Lang.T("Images par seconde"), Lang.T("60 conseillé. 120 / 144 : plus fluide mais plus lourd pendant un jeu."), fps);
        var q = new Segmented(new[] { Lang.T("Faible"), Lang.T("Moyenne"), Lang.T("Haute") }, (int)_s.Quality);
        q.SelectionChanged += i => Change(s => s.Quality = (Quality)i);
        Row(cap, IcSparkle, Lang.T("Qualité"), null, q, extra: _qualityInfo, last: true);
        UpdateQualityInfo();

        // --- Audio: PC sound and microphone, each with its device, volume and a live level bar ---
        var audio = Section(root, Lang.T("AUDIO"));
        _pc = new AudioSource(this, NAudio.CoreAudioApi.DataFlow.Render, () => _s.OutputDevice, id => Change(s => s.OutputDevice = id),
            () => _s.SystemVolume, v => AudioLoopback.SystemGain = v / 100f, v => Change(s => s.SystemVolume = v), () => _s.RecordSystemAudio);
        Row(audio, IcSpeaker, Lang.T("Son du PC"), Lang.T("Le jeu, Discord, la musique…"), Switch(_s.RecordSystemAudio, v => { Change(s => s.RecordSystemAudio = v); _pc.SetOn(v); }));
        audio.Children.Add(_pc);
        Separator(audio);
        _mic = new AudioSource(this, NAudio.CoreAudioApi.DataFlow.Capture, () => _s.MicDevice, id => Change(s => s.MicDevice = id),
            () => _s.MicVolume, v => AudioLoopback.MicGain = v / 100f, v => Change(s => s.MicVolume = v), () => _s.RecordMic);
        Row(audio, IcMic, Lang.T("Micro"), Lang.T("Ta voix dans les clips. Parle pour voir la barre bouger."), Switch(_s.RecordMic, v => { Change(s => s.RecordMic = v); _mic.SetOn(v); }));
        audio.Children.Add(_mic);
        Separator(audio);
        Row(audio, IcLayers, Lang.T("Pistes séparées"), Lang.T("Avec le micro : le jeu et ta voix aussi sur leurs propres pistes, pour le montage."),
            Switch(_s.SeparateTracks, v => Change(s => s.SeparateTracks = v)), last: true);
        IsVisibleChanged += (_, _) => { _pc.SetVisible(IsVisible); _mic.SetVisible(IsVisible); };
        Unloaded += (_, _) => { _pc.SetVisible(false); _mic.SetVisible(false); };

        // --- Where videos go ---
        var where = Section(root, Lang.T("EMPLACEMENT DES VIDÉOS"));
        _folderText.TextTrimming = TextTrimming.CharacterEllipsis;
        _folderText.TextWrapping = TextWrapping.NoWrap;
        _folderText.FontWeight = FontWeights.SemiBold;
        var ftexts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 16, 0) };
        ftexts.Children.Add(_folderText);
        _folderInfo.Margin = new Thickness(0, 3, 0, 0);
        ftexts.Children.Add(_folderInfo);
        var open = Ui.Button(Lang.T("Ouvrir"), "GhostButton", OpenFolder);
        var change = Ui.Button(Lang.T("Changer…"), "PrimaryButton", PickFolder);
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
        Separator(where);
        Row(where, IcGamepad, Lang.T("Ranger par jeu"), Lang.T("Un dossier par jeu, créé tout seul avec le logo du jeu (Roblox, Fortnite…)."),
            Switch(_s.SortByGame, v => Change(s => s.SortByGame = v)), last: true);
        UpdateFolder();

        // --- Shortcuts ---
        var sc = Section(root, Lang.T("RACCOURCIS"));
        Row(sc, IcKeyboard, Lang.T("Sauver un clip"), null, new HotkeyBox(this, () => _s.Hotkey, k => _s.Hotkey = k));
        Row(sc, IcRecord, Lang.T("Enregistrement libre"), null, new HotkeyBox(this, () => _s.RecordHotkey, k => _s.RecordHotkey = k));
        Row(sc, ClipCard.ShotIcon, Lang.T("Capture d'écran"), null, new HotkeyBox(this, () => _s.ShotHotkey, k => _s.ShotHotkey = k), last: true);

        // --- Appearance ---
        var look = Section(root, Lang.T("APPARENCE"));
        var swatches = new SwatchPicker(Theme.Accents, _s.AccentHex);
        swatches.Picked += hex => ChangeTheme(s => s.AccentHex = hex);
        Row(look, IcPalette, Lang.T("Couleur"), null, swatches);
        var themes = new ThemePicker(Theme.Themes, _s.Theme);
        themes.Picked += name => ChangeTheme(s => s.Theme = name);
        Row(look, IcWindow, Lang.T("Fond"), null, new Border(), last: true);
        themes.Margin = new Thickness(46, 0, 0, 14);
        look.Children.Add(themes);
        Separator(look);
        Row(look, IcWave, Lang.T("Animations"), null, Switch(_s.Animations, v =>
        {
            Ui.AnimationsEnabled = v;
            Change(s => s.Animations = v);
        }));

        Separator(look);
        string[] langCodes = { "", "fr", "en" };
        var lang = new Segmented(new[] { Lang.T("Automatique"), "Français", "English" }, Math.Max(0, Array.IndexOf(langCodes, _s.Language)));
        lang.SelectionChanged += i =>
        {
            Change(s => s.Language = langCodes[i]);
            bool was = Lang.English;
            Lang.Set(langCodes[i]);
            if (was != Lang.English)
                Dispatcher.BeginInvoke(() => ((App)Application.Current).ReopenMain(3), System.Windows.Threading.DispatcherPriority.Background);
        };
        Row(look, IcGlobe, Lang.T("Langue"), null, lang, last: true);

        // --- Sounds ---
        var snd = Section(root, Lang.T("SONS"));
        Row(snd, IcCheck, Lang.T("Sons"), Lang.T("Pour un clip, une capture, le début et la fin d'un enregistrement, la pause et la reprise."),
            Switch(_s.PlaySound, v => Change(s => s.PlaySound = v)));
        var vol = new VolumeSlider(_s.SoundVolume);
        vol.Committed += v => { Change(s => s.SoundVolume = v); Sounds.Play(Sfx.Clip); };
        Row(snd, IcSpeaker, Lang.T("Volume"), null, vol, last: true);

        // --- More (folded) ---
        var more = new StackPanel();
        var screens = System.Windows.Forms.Screen.AllScreens;
        if (screens.Length > 1)
        {
            var mon = new Segmented(screens.Select((sc2, i) => Lang.F("Écran {0}", i + 1) + (sc2.Primary ? " ★" : "")), Math.Min(_s.MonitorIndex, screens.Length - 1));
            mon.SelectionChanged += i => Change(s => s.MonitorIndex = i);
            Row(more, IcScreen, Lang.T("Écran filmé"), Lang.T("★ = écran principal."), mon);
        }
        Row(more, IcBubble, Lang.T("Notification à l'écran"), Lang.T("Petite carte en bas à droite, même en jeu."), Switch(_s.ShowOverlay, v => Change(s => s.ShowOverlay = v)));
        Row(more, IcStart, Lang.T("Lancer avec Windows"), Lang.T("Clipr démarre discrètement près de l'horloge."),
            Switch(Settings.StartWithWindows, v => { try { Settings.StartWithWindows = v; } catch (Exception ex) { Log.Write(ex.Message); } }));
        _encoderText.Text = Ffmpeg.FriendlyName(_s.Encoder);
        Row(more, IcChip, Lang.T("Encodage vidéo"), null, Ui.Button(Lang.T("Redétecter"), "GhostButton", () =>
        {
            _svc.ApplySettings(_svc.Settings.Clone(), redetect: true);
            _s = _svc.Settings.Clone();
            _encoderText.Text = Lang.T("Détection en cours…");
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
            _encoderText.Text = Ffmpeg.FriendlyName(_svc.Settings.Encoder) + (_svc.Settings.CaptureApi == "gdi" ? Lang.T(" · copie d'écran") : "");
            _s.Encoder = _svc.Settings.Encoder;
            _s.CaptureApi = _svc.Settings.CaptureApi;
        }
    }

    /// <summary>Another page (Home) changed a setting: show it here too.</summary>
    private void OnSettingsChanged()
    {
        _s = _svc.Settings.Clone();
        _dur.SetSelected(Math.Max(0, Array.IndexOf(Durations, _s.ClipSeconds)));
        UpdateQualityInfo();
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
            Quality.Faible => Lang.T("Léger, parfait pour Discord."),
            Quality.Haute => Lang.T("Le plus net, idéal pour YouTube."),
            _ => Lang.T("Le bon équilibre."),
        };
        _qualityInfo.Text = Lang.F("{0} Un clip de {1} ≈ {2:0} Mo (au plus {3:0} Mo par minute d'action).", what, len, Math.Max(1, typicalClip), maxMin);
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
            _folderInfo.Text = clips.Count == 0 ? Lang.T("Aucune vidéo pour l'instant") : Lang.F(clips.Count > 1 ? "{0} vidéos" : "{0} vidéo", clips.Count) + $" · {size}";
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
        var dlg = new Microsoft.Win32.OpenFolderDialog { InitialDirectory = _svc.Settings.OutputFolder, Title = Lang.T("Où ranger tes vidéos ?") };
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

    /// <summary>Device picker + volume + live level bar under an audio switch. Shown only when the switch is on.</summary>
    private sealed class AudioSource : StackPanel
    {
        private readonly NAudio.CoreAudioApi.DataFlow _flow;
        private readonly Func<string> _device;
        private readonly Action<string> _setDevice;
        private readonly Func<int> _volume;
        private readonly Func<bool> _on;
        private readonly TextBlock _deviceText = new() { FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        private readonly Border _deviceButton;
        private readonly Border _fill = new() { CornerRadius = new CornerRadius(4), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
        private readonly Border _peakTick = new() { Width = 2, CornerRadius = new CornerRadius(1), HorizontalAlignment = HorizontalAlignment.Left, Background = Brushes.White, Opacity = 0 };
        private readonly Grid _track = new() { Height = 8, VerticalAlignment = VerticalAlignment.Center };
        private readonly System.Windows.Threading.DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
        private AudioMeter? _meter;
        private bool _visible;
        private double _level, _peak;
        private DateTime _peakAt;
        private int _liveVolume;

        public AudioSource(SettingsPage page, NAudio.CoreAudioApi.DataFlow flow, Func<string> device, Action<string> setDevice,
            Func<int> volume, Action<int> liveVolume, Action<int> commitVolume, Func<bool> on)
        {
            _flow = flow; _device = device; _setDevice = setDevice; _volume = volume; _on = on;
            _liveVolume = volume();
            Margin = new Thickness(46, 0, 0, 14);

            // device picker
            var row = new DockPanel();
            row.Children.Add(_deviceText);
            var chevron = Ui.Icon("M7,10 L12,15 L17,10", 11, Ui.Brush("SubText"), 2);
            chevron.Margin = new Thickness(8, 1, 0, 0);
            DockPanel.SetDock(chevron, Dock.Right);
            row.Children.Insert(0, chevron);
            _deviceButton = new Border
            {
                Background = Ui.Brush("Surface2"), CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 8, 12, 8),
                Cursor = Cursors.Hand, Child = row, Margin = new Thickness(0, 0, 0, 10),
            };
            _deviceButton.MouseEnter += (_, _) => _deviceButton.Background = Ui.Brush("Surface3");
            _deviceButton.MouseLeave += (_, _) => _deviceButton.Background = Ui.Brush("Surface2");
            _deviceButton.MouseLeftButtonUp += (_, e) => { e.Handled = true; OpenList(); };
            Children.Add(_deviceButton);

            // level bar + volume
            _track.Children.Add(new Border { CornerRadius = new CornerRadius(4), Background = Ui.Brush("Surface3") });
            _fill.Background = new LinearGradientBrush(new GradientStopCollection
            {
                new GradientStop(Theme.Parse("#34D399"), 0), new GradientStop(Theme.Parse("#34D399"), 0.6),
                new GradientStop(Theme.Parse("#FBBF24"), 0.82), new GradientStop(Theme.Parse("#EF4444"), 1),
            }, new Point(0, 0), new Point(1, 0)) { MappingMode = BrushMappingMode.Absolute };
            _track.Children.Add(_fill);
            _track.Children.Add(_peakTick);
            _track.SizeChanged += (_, e) => ((LinearGradientBrush)_fill.Background).EndPoint = new Point(e.NewSize.Width, 0);
            var vol = new VolumeSlider(volume(), 200);
            vol.Changed += v => { _liveVolume = v; liveVolume(v); };
            vol.Committed += v => { _liveVolume = v; commitVolume(v); };
            var meterRow = new Grid();
            meterRow.ColumnDefinitions.Add(new ColumnDefinition());
            meterRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            meterRow.Children.Add(_track);
            Grid.SetColumn(vol, 1);
            vol.Margin = new Thickness(14, 0, 0, 0);
            meterRow.Children.Add(vol);
            Children.Add(meterRow);

            _timer.Tick += (_, _) => Tick();
            UpdateName();
            if (!on()) { Visibility = Visibility.Collapsed; Opacity = 0; }
        }

        private void UpdateName()
        {
            string id = _device();
            var match = AudioDevices.List(_flow).FirstOrDefault(d => d.Id == id);
            _deviceText.Text = match != null ? match.Name : Lang.T("Par défaut (") + AudioDevices.DefaultName(_flow) + ")";
            _deviceText.Foreground = Ui.Brush("Text");
        }

        private void OpenList()
        {
            var popup = new System.Windows.Controls.Primitives.Popup
            {
                PlacementTarget = _deviceButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom, VerticalOffset = 4,
                StaysOpen = false, AllowsTransparency = true, PopupAnimation = System.Windows.Controls.Primitives.PopupAnimation.Fade,
            };
            var list = new StackPanel { MinWidth = _deviceButton.ActualWidth };
            var options = new List<AudioDevices.Device> { new("", Lang.T("Par défaut (") + AudioDevices.DefaultName(_flow) + ")") };
            options.AddRange(AudioDevices.List(_flow));
            foreach (var d in options)
            {
                var dev = d;
                bool on = d.Id == _device();
                var t = Ui.Text(d.Name, "Body", 13);
                t.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
                t.TextTrimming = TextTrimming.CharacterEllipsis;
                t.TextWrapping = TextWrapping.NoWrap;
                var item = new Border { Padding = new Thickness(12, 7, 12, 7), CornerRadius = new CornerRadius(8), Cursor = Cursors.Hand, Child = t,
                    Background = on ? Ui.Brush("Surface3") : Brushes.Transparent };
                item.MouseEnter += (_, _) => { if (!on) item.Background = Ui.Brush("Surface2"); };
                item.MouseLeave += (_, _) => { if (!on) item.Background = Brushes.Transparent; };
                item.MouseLeftButtonUp += (_, e) =>
                {
                    e.Handled = true;
                    popup.IsOpen = false;
                    _setDevice(dev.Id);
                    UpdateName();
                    Ui.Pop(_deviceButton, 1.03);
                    Restart();
                };
                list.Children.Add(item);
            }
            popup.Child = new Border
            {
                Background = Ui.Brush("Surface"), BorderBrush = Ui.Brush("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12),
                Padding = new Thickness(4), Child = list, Margin = new Thickness(0, 0, 14, 14), MaxWidth = 460,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Opacity = 0.5, Color = Colors.Black },
            };
            popup.IsOpen = true;
        }

        public void SetOn(bool on)
        {
            if (on)
            {
                Visibility = Visibility.Visible;
                Ui.Animate(this, OpacityProperty, 1, 220);
                UpdateName();
            }
            else Ui.Animate(this, OpacityProperty, 0, 160, done: () => { if (!_on()) Visibility = Visibility.Collapsed; });
            Restart();
        }

        public void SetVisible(bool visible)
        {
            _visible = visible;
            Restart();
        }

        /// <summary>The meter only listens while the page is shown and the source is on.</summary>
        private void Restart()
        {
            _meter?.Dispose();
            _meter = null;
            _timer.Stop();
            _level = 0; _fill.Width = 0; _peakTick.Opacity = 0;
            if (!_visible || !_on()) return;
            string id = _device();
            var flow = _flow;
            Task.Run(() => new AudioMeter(id, flow)).ContinueWith(t => Dispatcher.BeginInvoke(() =>
            {
                if (!_visible || !_on() || _device() != id) { t.Result.Dispose(); return; }
                _meter?.Dispose();
                _meter = t.Result;
                _timer.Start();
            }));
        }

        private void Tick()
        {
            if (_meter == null) return;
            float p = _meter.TakePeak() * _liveVolume / 100f;
            // dB scale (-50..0 dB) feels like what you hear; falls back smoothly
            double target = p <= 0.0001 ? 0 : Math.Clamp((20 * Math.Log10(p) + 50) / 50, 0, 1);
            _level = target > _level ? target : _level * 0.86;
            double w = Math.Max(0, _track.ActualWidth);
            _fill.Width = w * _level;
            if (_level >= _peak || (DateTime.Now - _peakAt).TotalMilliseconds > 900) { _peak = _level; _peakAt = DateTime.Now; }
            _peakTick.Margin = new Thickness(Math.Max(0, w * _peak - 2), 0, 0, 0);
            _peakTick.Opacity = _peak > 0.02 ? 0.85 : 0;
        }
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
            _text.Text = Lang.T("Appuie sur une touche…");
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
                _text.Text = Lang.T("Ajoute Ctrl, Alt ou Maj");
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
