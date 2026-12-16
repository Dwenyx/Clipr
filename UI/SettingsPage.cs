using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Clipr.UI;

/// <summary>All settings on one scrolling page; changes apply instantly.</summary>
public sealed class SettingsPage : UserControl
{
    private static readonly int[] Durations = { 15, 30, 60, 120, 300 };
    private static readonly int[] FpsOptions = { 30, 60, 120, 144 };
    private readonly ClipService _svc;
    private Settings _s;
    private readonly TextBlock _folderText = Ui.Text("", "Body");
    private readonly TextBlock _folderInfo = Ui.Text("", "Sub", 12.5);
    private readonly TextBlock _encoderText = Ui.Text("", "Sub");
    private readonly TextBlock _qualityNumbers = Ui.Text("", "Body", 13.5);
    private readonly TextBlock _qualityText = Ui.Text("", "Sub", 12.5);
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
        Row(cap, "Durée du clip", "Ce qui est sauvé quand tu appuies sur le raccourci.", _dur);
        var fps = new Segmented(FpsOptions.Select(f => $"{f}"), Math.Max(0, Array.IndexOf(FpsOptions, _s.Fps)));
        fps.SelectionChanged += i => Change(s => s.Fps = FpsOptions[i]);
        Row(cap, "Images par seconde", "120 et 144 : ultra fluide et parfait pour les ralentis, si ton écran et ta carte graphique suivent.", fps);
        var q = new Segmented(new[] { "Faible", "Moyenne", "Haute" }, (int)_s.Quality);
        q.SelectionChanged += i => Change(s => s.Quality = (Quality)i);
        Row(cap, "Qualité", "Plus la qualité est haute, plus l'image est nette et les fichiers lourds.", q, last: true);
        var infoStack = new StackPanel();
        infoStack.Children.Add(_qualityNumbers);
        _qualityText.Margin = new Thickness(0, 3, 0, 0);
        infoStack.Children.Add(_qualityText);
        var infoIcon = Ui.Icon("M12,3 A9,9 0 1 1 11.99,3 Z M12,11 L12,16.5 M12,7.6 L12,7.7", 18, Ui.Brush("Accent"), 1.8);
        infoIcon.VerticalAlignment = VerticalAlignment.Top;
        infoIcon.Margin = new Thickness(0, 1, 12, 0);
        var infoRow = new DockPanel();
        DockPanel.SetDock(infoIcon, Dock.Left);
        infoRow.Children.Add(infoIcon);
        infoRow.Children.Add(infoStack);
        cap.Children.Add(new Border { Background = Ui.Brush("Surface2"), CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 11, 14, 12), Margin = new Thickness(0, 0, 0, 12), Child = infoRow });
        Separator(cap);
        var screens = System.Windows.Forms.Screen.AllScreens;
        if (screens.Length > 1)
        {
            var mon = new Segmented(screens.Select((sc, i) => $"Écran {i + 1}{(sc.Primary ? " ★" : "")}"), Math.Min(_s.MonitorIndex, screens.Length - 1));
            mon.SelectionChanged += i => Change(s => s.MonitorIndex = i);
            Row(cap, "Écran", "★ = écran principal.", mon);
        }
        Row(cap, "Son du PC", "Le son du jeu, de Discord, etc.", Switch(_s.RecordSystemAudio, v => Change(s => s.RecordSystemAudio = v)), last: true);
        UpdateQualityInfo();

        // --- Where videos go ---
        var where = Section(root, "EMPLACEMENT DES VIDÉOS");
        var badge = new Grid { Width = 42, Height = 42, VerticalAlignment = VerticalAlignment.Center };
        badge.Children.Add(new Border { CornerRadius = new CornerRadius(12), Background = Ui.Brush("Accent"), Opacity = 0.16 });
        badge.Children.Add(Ui.Icon("M3,7 L9,7 L11,9 L21,9 L21,19 L3,19 Z", 20, Ui.Brush("Accent"), 1.9));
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
        fgrid.Children.Add(badge);
        Grid.SetColumn(ftexts, 1); fgrid.Children.Add(ftexts);
        Grid.SetColumn(fbuttons, 2); fgrid.Children.Add(fbuttons);
        where.Children.Add(fgrid);
        UpdateFolder();

        // --- Shortcuts ---
        var sc = Section(root, "RACCOURCIS");
        Row(sc, "Sauver un clip", "Les dernières secondes, d'une touche.", new HotkeyBox(this, () => _s.Hotkey, k => _s.Hotkey = k));
        Row(sc, "Enregistrement libre", "Démarre, puis arrête quand tu veux.", new HotkeyBox(this, () => _s.RecordHotkey, k => _s.RecordHotkey = k), last: true);

        // --- Appearance ---
        var look = Section(root, "APPARENCE");
        var swatches = new SwatchPicker(Theme.Accents, _s.AccentHex);
        swatches.Picked += hex => ChangeTheme(s => s.AccentHex = hex);
        Row(look, "Couleur", "Boutons, sélection et indicateurs.", swatches);
        var themes = new ThemePicker(Theme.Themes, _s.Theme);
        themes.Picked += name => ChangeTheme(s => s.Theme = name);
        var themeLabel = Ui.Text("Fond", "Body");
        themeLabel.Margin = new Thickness(0, 12, 0, 2);
        look.Children.Add(themeLabel);
        var themeHint = Ui.Text("Chaque fond a sa teinte ; elle se mélange légèrement à ta couleur.", "Sub", 12.5);
        look.Children.Add(themeHint);
        themes.Margin = new Thickness(0, 12, 0, 14);
        look.Children.Add(themes);
        Separator(look);
        Row(look, "Animations", "Désactive-les pour une interface instantanée.", Switch(_s.Animations, v =>
        {
            Ui.AnimationsEnabled = v;
            Change(s => s.Animations = v);
        }), last: true);

        // --- Sounds ---
        var snd = Section(root, "SONS ET NOTIFICATIONS");
        Row(snd, "Sons de l'interface", "Clics, interrupteurs, pause.", Switch(_s.UiSounds, v => Change(s => s.UiSounds = v)));
        var packs = new[] { "Doux", "Mécanique" };
        var pack = new Segmented(packs, Math.Max(0, Array.IndexOf(packs, _s.SoundPack)));
        pack.SelectionChanged += i => { Change(s => s.SoundPack = packs[i]); Sounds.Play(Sfx.ToggleOn); };
        Row(snd, "Style des clics", "Doux et feutré, ou mécanique façon clavier.", pack);
        var vol = new VolumeSlider(_s.SoundVolume);
        vol.Committed += v => { Change(s => s.SoundVolume = v); Sounds.Play(Sfx.Saved); };
        Row(snd, "Volume", null, vol);
        Row(snd, "Son quand un clip est sauvé", null, Switch(_s.PlaySound, v => Change(s => s.PlaySound = v)));
        Row(snd, "Notification à l'écran", "Petite carte en bas à droite, même en jeu (fenêtré / sans bordure).", Switch(_s.ShowOverlay, v => Change(s => s.ShowOverlay = v)), last: true);

        // --- System ---
        var sys = Section(root, "SYSTÈME");
        Row(sys, "Lancer avec Windows", "Clipr démarre discrètement près de l'horloge.",
            Switch(Settings.StartWithWindows, v => { try { Settings.StartWithWindows = v; } catch (Exception ex) { Log.Write(ex.Message); } }));
        _encoderText.Text = Ffmpeg.FriendlyName(_s.Encoder);
        Row(sys, "Encodage vidéo", null, Ui.Button("Redétecter", "GhostButton", () =>
        {
            _svc.ApplySettings(_svc.Settings.Clone(), redetect: true);
            _s = _svc.Settings.Clone();
            _encoderText.Text = "Détection en cours…";
        }), last: true, extra: _encoderText);

        Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        int k = 0;
        foreach (FrameworkElement child in root.Children) Ui.Enter(child, Math.Min(k++, 8) * 40);
        _svc.StateChanged += OnState;
        _svc.SettingsChanged += OnSettingsChanged;
        ClipLibrary.Deleted += OnClipsChanged;
        _svc.ClipSaved += OnClipSaved;
    }

    public void Detach()
    {
        _svc.StateChanged -= OnState;
        _svc.SettingsChanged -= OnSettingsChanged;
        ClipLibrary.Deleted -= OnClipsChanged;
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
        int video = ReplayBuffer.BitrateFor(_s.Quality, _s.Fps);
        double kbps = video + 160;
        double perMin = kbps * 60 / 8 / 1000; // Mo
        double perClip = kbps * _s.ClipSeconds / 8 / 1000;
        string len = _s.ClipSeconds < 60 ? $"{_s.ClipSeconds} s" : $"{_s.ClipSeconds / 60} min";
        _qualityNumbers.Text = $"{video / 1000.0:0.#} Mb/s  ·  ≈ {perMin:0} Mo par minute  ·  un clip de {len} ≈ {perClip:0} Mo";
        _qualityText.Text = (_s.Quality switch
        {
            Quality.Faible => "Faible : léger et rapide à envoyer (Discord…). Un peu moins net quand ça bouge beaucoup.",
            Quality.Haute => "Haute : très net même dans l'action rapide, idéal pour YouTube. Fichiers lourds.",
            _ => "Moyenne : le bon équilibre. Net en jeu, fichiers raisonnables.",
        }) + $" En {_s.Fps} images par seconde.";
    }

    private void UpdateFolder()
    {
        _folderText.Text = _svc.Settings.OutputFolder;
        _folderText.ToolTip = _svc.Settings.OutputFolder;
        try
        {
            var clips = ClipLibrary.List(_svc.Settings.OutputFolder);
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

    private static void Separator(StackPanel rows) => rows.Children.Add(new Border { Height = 1, Background = Ui.Brush("Line") });

    private static CheckBox Switch(bool value, Action<bool> changed)
    {
        var c = new CheckBox { Style = Ui.Style("Switch"), IsChecked = value, VerticalAlignment = VerticalAlignment.Center };
        c.Checked += (_, _) => { Sounds.Play(Sfx.ToggleOn); changed(true); };
        c.Unchecked += (_, _) => { Sounds.Play(Sfx.ToggleOff); changed(false); };
        return c;
    }

    private static StackPanel Section(StackPanel root, string title)
    {
        var wrap = new StackPanel { Margin = new Thickness(0, 0, 0, 22) };
        wrap.Children.Add(Ui.Text(title, "H2"));
        var rows = new StackPanel();
        wrap.Children.Add(Ui.Card(rows, new Thickness(20, 6, 20, 6)));
        root.Children.Add(wrap);
        return rows;
    }

    private static void Row(StackPanel rows, string label, string? hint, FrameworkElement control, bool last = false, FrameworkElement? extra = null)
    {
        var grid = new Grid { Margin = new Thickness(0, 12, 0, 12) };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 20, 0) };
        texts.Children.Add(Ui.Text(label, "Body"));
        if (hint != null)
        {
            var h = Ui.Text(hint, "Sub", 12.5);
            h.Margin = new Thickness(0, 2, 0, 0);
            texts.Children.Add(h);
        }
        if (extra != null) { extra.Margin = new Thickness(0, 2, 0, 0); texts.Children.Add(extra); }
        grid.Children.Add(texts);
        control.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(control, 1);
        grid.Children.Add(control);
        rows.Children.Add(grid);
        if (!last) rows.Children.Add(new Border { Height = 1, Background = Ui.Brush("Line") });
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
            Sounds.Play(Sfx.Click);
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
            Sounds.Play(Sfx.ToggleOn);
            End();
            Ui.Pop(this, 1.08);
            Keyboard.ClearFocus();
        }
    }
}
