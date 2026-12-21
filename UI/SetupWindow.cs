using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;
using System.Windows.Shell;

namespace Clipr.UI;

/// <summary>Custom installer: welcome → animated progress (copy, download, GPU, shortcuts) → done.</summary>
public sealed class SetupWindow : Window
{
    private readonly Grid _stage = new();
    private readonly bool _update;
    private string _dir;
    private bool _desktop = true, _startup = true;
    private string? _installedExe;
    private bool _busy;

    // progress page parts
    private readonly Path _arc = new() { StrokeThickness = 8, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
    private readonly TextBlock _pct = new() { FontSize = 30, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly List<StepRow> _steps = new();
    private double _shown, _target;

    private static readonly (Installer.Step step, string label, double weight)[] Plan =
    {
        (Installer.Step.Copy, Lang.T("Installation de Clipr"), 0.40),
        (Installer.Step.Download, Lang.T("Installation du moteur vidéo"), 0.45),
        (Installer.Step.Detect, Lang.T("Détection de ta carte graphique"), 0.12),
        (Installer.Step.Finish, Lang.T("Raccourcis et finitions"), 0.03),
    };

    private readonly bool _auto;

    /// <param name="autoUpdate">Started by the in-app updater: no questions, install, relaunch.</param>
    public SetupWindow(bool autoUpdate = false)
    {
        _auto = autoUpdate && Installer.InstalledDir != null;
        _update = Installer.InstalledDir != null;
        if (_auto)
        {
            _desktop = File.Exists(Installer.DesktopShortcut);
            try { _startup = Settings.StartWithWindows; } catch { }
        }
        _dir = Installer.InstalledDir ?? Installer.DefaultDir;
        Title = Lang.T("Installation de Clipr");
        Width = 560; Height = 440;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Ui.Brush("Bg");
        FontFamily = (FontFamily)Application.Current.Resources["UiFont"];
        Foreground = Ui.Brush("Text");
        Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/Assets/Clipr.ico"));
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 40, GlassFrameThickness = new Thickness(0), ResizeBorderThickness = new Thickness(0), UseAeroCaptionButtons = false });
        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            int dark = 1, round = 2;
            DwmSetWindowAttribute(h, 20, ref dark, sizeof(int));
            DwmSetWindowAttribute(h, 33, ref round, sizeof(int));
        };

        var close = new Button { Style = Ui.Style("CaptionButton"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
        close.Content = new Path { Data = Geometry.Parse("M0,0 L10,10 M10,0 L0,10"), Stroke = Ui.Brush("SubText"), StrokeThickness = 1.2 };
        WindowChrome.SetIsHitTestVisibleInChrome(close, true);
        close.Click += (_, _) => { if (!_busy) Close(); };

        var root = new Grid();
        root.Children.Add(_stage);
        root.Children.Add(close);
        Content = root;

        Loaded += (_, _) => { if (_auto) StartInstall(); else Show(WelcomePage()); };
        Closing += (_, e) => { if (_busy) e.Cancel = true; };
    }

    private void Show(FrameworkElement page, bool forward = true)
    {
        var old = _stage.Children.Count > 0 ? (FrameworkElement)_stage.Children[0] : null;
        if (old != null)
        {
            var ot = new TranslateTransform();
            old.RenderTransform = ot;
            old.IsHitTestVisible = false;
            Ui.Animate(ot, TranslateTransform.XProperty, forward ? -40 : 40, 260);
            Ui.Animate(old, OpacityProperty, 0, 200, done: () => _stage.Children.Remove(old));
        }
        var nt = new TranslateTransform(forward ? 50 : -50, 0);
        page.RenderTransform = nt;
        page.Opacity = 0;
        _stage.Children.Add(page);
        Ui.Animate(page, OpacityProperty, 1, 320, Ui.Out, 90, 0);
        Ui.Animate(nt, TranslateTransform.XProperty, 0, 420, Ui.Out, 90);
    }

    // ---------------- Pages ----------------

    private FrameworkElement WelcomePage()
    {
        var sp = new StackPanel { Margin = new Thickness(44, 46, 44, 30) };
        sp.Children.Add(Ui.Logo(72, animate: true));
        var h = Ui.Text(_update ? Lang.T("Mettre Clipr à jour") : Lang.T("Installer Clipr"), "H1");
        h.Margin = new Thickness(0, 22, 0, 6);
        sp.Children.Add(h);
        sp.Children.Add(Ui.Text(Lang.T("Enregistre tes meilleurs moments, sans ralentir ton PC."), "Sub", 14));

        var opts = new StackPanel { Margin = new Thickness(0, 26, 0, 0) };
        var folderText = Ui.Text(_dir, "Sub", 12.5);
        folderText.TextTrimming = TextTrimming.CharacterEllipsis;
        folderText.TextWrapping = TextWrapping.NoWrap;
        var change = Ui.Button(Lang.T("Changer"), "GhostButton", () =>
        {
            var dlg = new Microsoft.Win32.OpenFolderDialog { Title = Lang.T("Où installer Clipr ?") };
            if (dlg.ShowDialog(this) == true)
            {
                _dir = Installer.NormalizeDir(dlg.FolderName);
                folderText.Text = _dir;
            }
        });
        change.Padding = new Thickness(12, 6, 12, 6);
        var folderRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        DockPanel.SetDock(change, Dock.Right);
        folderRow.Children.Add(change);
        var ft = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        ft.Children.Add(Ui.Text("Dossier", "Body", 13.5));
        ft.Children.Add(folderText);
        folderRow.Children.Add(ft);
        if (!_update) opts.Children.Add(folderRow);
        opts.Children.Add(SwitchRow(Lang.T("Raccourci sur le bureau"), _desktop, v => _desktop = v));
        opts.Children.Add(SwitchRow(Lang.T("Lancer avec Windows"), _startup, v => _startup = v));
        sp.Children.Add(opts);

        var go = Ui.Button(_update ? Lang.T("Mettre à jour") : Lang.T("Installer"), "PrimaryButton", StartInstall);
        go.HorizontalAlignment = HorizontalAlignment.Right;
        go.Margin = new Thickness(0, 24, 0, 0);
        go.MinWidth = 150;
        sp.Children.Add(go);

        int i = 0;
        foreach (FrameworkElement c in sp.Children) Ui.Enter(c, 120 + i++ * 55);
        return sp;
    }

    private static FrameworkElement SwitchRow(string label, bool value, Action<bool> changed)
    {
        var d = new DockPanel { Margin = new Thickness(0, 6, 0, 6) };
        var c = new CheckBox { Style = Ui.Style("Switch"), IsChecked = value };
        c.Checked += (_, _) => { changed(true); };
        c.Unchecked += (_, _) => { changed(false); };
        DockPanel.SetDock(c, Dock.Right);
        d.Children.Add(c);
        d.Children.Add(Ui.Text(label, "Body", 13.5));
        return d;
    }

    private FrameworkElement ProgressPage()
    {
        var grid = new Grid { Margin = new Thickness(44, 50, 44, 34) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());

        var ring = new Grid { Width = 150, Height = 150, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 20, 0, 0) };
        ring.Children.Add(new Ellipse { Stroke = Ui.Brush("Surface2"), StrokeThickness = 8 });
        _arc.Stroke = Ui.Brush("Accent");
        _arc.Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 0, Color = Ui.Color("AccentColor"), Opacity = 0.6 };
        ring.Children.Add(_arc);
        _pct.Foreground = Ui.Brush("Text");
        _pct.FontFamily = (FontFamily)Application.Current.Resources["DisplayFont"];
        ring.Children.Add(_pct);
        grid.Children.Add(ring);

        var list = new StackPanel { Margin = new Thickness(36, 0, 0, 0) };
        var h = Ui.Text(_update ? Lang.T("Mise à jour…") : Lang.T("Installation…"), "H1");
        h.FontSize = 24;
        h.Margin = new Thickness(0, 0, 0, 18);
        list.Children.Add(h);
        foreach (var p in Plan)
        {
            var row = new StepRow(p.label);
            _steps.Add(row);
            list.Children.Add(row.Root);
        }
        Grid.SetColumn(list, 1);
        grid.Children.Add(list);

        SetArc(0);
        CompositionTarget.Rendering += Tick;
        return grid;
    }

    private void Tick(object? sender, EventArgs e)
    {
        // ease the displayed value toward the real one: smooth even with bursty downloads
        _shown += (_target - _shown) * 0.12;
        if (Math.Abs(_target - _shown) < 0.0005) _shown = _target;
        SetArc(_shown);
    }

    private void SetArc(double frac)
    {
        frac = Math.Clamp(frac, 0, 0.9999);
        const double r = 71, c = 75;
        double angle = frac * 2 * Math.PI;
        var start = new Point(c, c - r);
        var end = new Point(c + r * Math.Sin(angle), c - r * Math.Cos(angle));
        var fig = new PathFigure { StartPoint = start, IsClosed = false };
        fig.Segments.Add(new ArcSegment(end, new Size(r, r), 0, angle > Math.PI, SweepDirection.Clockwise, true));
        _arc.Data = frac <= 0.001 ? Geometry.Empty : new PathGeometry(new[] { fig });
        _pct.Text = $"{Math.Round(frac * 100)}%";
    }

    private async void StartInstall()
    {
        _busy = true;
        Show(ProgressPage());
        var weights = Plan.ToDictionary(p => p.step, p => p.weight);
        double before(Installer.Step s) => Plan.TakeWhile(p => p.step != s).Sum(p => p.weight);
        var progress = new Progress<(Installer.Step step, double frac, string detail)>(p =>
        {
            _target = before(p.step) + weights[p.step] * p.frac;
            int idx = Array.FindIndex(Plan, x => x.step == p.step);
            for (int i = 0; i < _steps.Count; i++)
            {
                if (i < idx) _steps[i].SetDone(null);
                else if (i == idx)
                {
                    if (p.frac >= 1) _steps[i].SetDone(p.detail);
                    else _steps[i].SetActive(p.detail);
                }
            }
        });
        try
        {
            _installedExe = await Installer.InstallAsync(new Installer.Options(_dir, _desktop, _startup), progress, CancellationToken.None);
            _target = 1;
            await Task.Delay(700);
            CompositionTarget.Rendering -= Tick;
            _busy = false;
            Sounds.Play(Sfx.Done);
            Show(DonePage());
            if (_auto)
            {
                var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1600) };
                t.Tick += (_, _) => { t.Stop(); Launch(); };
                t.Start();
            }
        }
        catch (Exception ex)
        {
            Log.Write("Install failed: " + ex);
            CompositionTarget.Rendering -= Tick;
            _busy = false;
            Sounds.Play(Sfx.Error);
            Show(ErrorPage(ex.Message));
        }
    }

    private FrameworkElement DonePage()
    {
        var sp = new StackPanel { Margin = new Thickness(44, 52, 44, 30), HorizontalAlignment = HorizontalAlignment.Center };
        var badge = new Grid { Width = 96, Height = 96, HorizontalAlignment = HorizontalAlignment.Center };
        var circle = new Ellipse { Fill = Ui.Brush("Green"), Effect = new DropShadowEffect { BlurRadius = 30, ShadowDepth = 0, Color = Ui.Color("GreenColor"), Opacity = 0.5 } };
        badge.Children.Add(circle);
        // check mark drawn stroke by stroke
        var check = new Path
        {
            Data = Geometry.Parse("M28,50 L42,64 L70,34"), Stroke = Ui.Brush("Bg"), StrokeThickness = 8,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
            StrokeDashArray = new DoubleCollection { 10, 10 }, StrokeDashOffset = 10,
        };
        badge.Children.Add(check);
        sp.Children.Add(badge);
        Ui.Pop(badge, 0.4);
        Ui.Animate(check, Shape.StrokeDashOffsetProperty, 0, 520, Ui.Out, 260, 10);

        var h = Ui.Text(_update ? Lang.T("Clipr est à jour !") : Lang.T("Clipr est installé !"), "H1");
        h.HorizontalAlignment = HorizontalAlignment.Center;
        h.Margin = new Thickness(0, 26, 0, 8);
        sp.Children.Add(h);
        var s = Settings.Load();
        var tip = Ui.Text(Lang.F("En jeu, appuie sur {0} pour sauver les {1} dernières secondes.", Settings.HotkeyToText(s.Hotkey), s.ClipSeconds), "Sub", 14);
        tip.TextAlignment = TextAlignment.Center;
        tip.MaxWidth = 380;
        sp.Children.Add(tip);
        var go = Ui.Button("Lancer Clipr", "PrimaryButton", Launch);
        go.HorizontalAlignment = HorizontalAlignment.Center;
        go.Margin = new Thickness(0, 28, 0, 0);
        go.MinWidth = 170;
        sp.Children.Add(go);
        Ui.Enter(h, 380); Ui.Enter(tip, 450); Ui.Enter(go, 520);
        return sp;
    }

    private FrameworkElement ErrorPage(string message)
    {
        var sp = new StackPanel { Margin = new Thickness(44, 60, 44, 30) };
        var h = Ui.Text(Lang.T("Oups, l'installation a échoué"), "H1");
        h.FontSize = 24;
        sp.Children.Add(h);
        var m = Ui.Text(message, "Sub", 14);
        m.Margin = new Thickness(0, 10, 0, 0);
        sp.Children.Add(m);
        var hint = Ui.Text(Lang.T("Réessaie, et si ça recommence envoie-moi le journal : ") + System.IO.Path.Combine(Log.Dir, "log.txt"), "Sub", 12.5);
        hint.Margin = new Thickness(0, 14, 0, 0);
        sp.Children.Add(hint);
        var retry = Ui.Button(Lang.T("Réessayer"), "PrimaryButton", () => { _steps.Clear(); _shown = _target = 0; StartInstall(); });
        retry.HorizontalAlignment = HorizontalAlignment.Left;
        retry.Margin = new Thickness(0, 26, 0, 0);
        sp.Children.Add(retry);
        return sp;
    }

    private void Launch()
    {
        if (_installedExe != null)
            Process.Start(new ProcessStartInfo(_installedExe, "--welcome") { UseShellExecute = false, WorkingDirectory = System.IO.Path.GetDirectoryName(_installedExe)! });
        Close();
    }

    /// <summary>One line of the progress list: idle ring → spinner → green check.</summary>
    private sealed class StepRow
    {
        public readonly Grid Root = new() { Margin = new Thickness(0, 7, 0, 7) };
        private readonly Ellipse _idle = new() { Width = 20, Height = 20, StrokeThickness = 2 };
        private readonly Path _spinner;
        private readonly Grid _done = new() { Width = 20, Height = 20, Visibility = Visibility.Collapsed };
        private readonly TextBlock _label, _detail;
        private int _state; // 0 idle, 1 active, 2 done

        public StepRow(string label)
        {
            _idle.Stroke = Ui.Brush("Surface3");
            _spinner = new Path
            {
                Data = Geometry.Parse("M10,1 A9,9 0 0 1 19,10"), Stroke = Ui.Brush("Accent"), StrokeThickness = 2.4,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, Width = 20, Height = 20,
                Visibility = Visibility.Collapsed, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new RotateTransform(),
            };
            _done.Children.Add(new Ellipse { Fill = Ui.Brush("Green") });
            _done.Children.Add(Ui.Icon("M5.5,10.5 L8.5,13.5 L14.5,7", 12, Ui.Brush("Bg"), 2.4));

            Root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
            Root.ColumnDefinitions.Add(new ColumnDefinition());
            var icon = new Grid { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 0, 0) };
            icon.Children.Add(_idle);
            icon.Children.Add(_spinner);
            icon.Children.Add(_done);
            Root.Children.Add(icon);

            var texts = new StackPanel();
            _label = Ui.Text(label, "Body", 14);
            _label.Foreground = Ui.Brush("SubText");
            _detail = Ui.Text("", "Sub", 12.5);
            _detail.Visibility = Visibility.Collapsed;
            texts.Children.Add(_label);
            texts.Children.Add(_detail);
            Grid.SetColumn(texts, 1);
            Root.Children.Add(texts);
        }

        public void SetActive(string detail)
        {
            if (_state == 0)
            {
                _state = 1;
                _idle.Visibility = Visibility.Collapsed;
                _spinner.Visibility = Visibility.Visible;
                ((RotateTransform)_spinner.RenderTransform).BeginAnimation(RotateTransform.AngleProperty,
                    new DoubleAnimation(0, 360, TimeSpan.FromSeconds(0.8)) { RepeatBehavior = RepeatBehavior.Forever });
                _label.Foreground = Ui.Brush("Text");
                _detail.Visibility = Visibility.Visible;
                Ui.Enter(_detail, 0, 6, 220);
            }
            if (_state == 1) _detail.Text = detail;
        }

        public void SetDone(string? detail)
        {
            if (_state == 2) return;
            if (_state == 0) SetActive(detail ?? "");
            _state = 2;
            ((RotateTransform)_spinner.RenderTransform).BeginAnimation(RotateTransform.AngleProperty, null);
            _spinner.Visibility = Visibility.Collapsed;
            _done.Visibility = Visibility.Visible;
            Ui.Pop(_done, 0.3);
           
            if (detail != null) _detail.Text = detail;
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
}
