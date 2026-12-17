using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using Path = System.Windows.Shapes.Path;

namespace Clipr.UI;

/// <summary>
/// Gallery of clips with collections: Favorites and the user's folders (real sub-folders of the clips folder).
/// Hold a clip, then drag it onto a folder to file it.
/// </summary>
public sealed class ClipsPage : UserControl
{
    private const string FolderIcon = "M3,7 L9,7 L11,9 L21,9 L21,19 L3,19 Z";
    private const string PlusIcon = "M12,5 L12,19 M5,12 L19,12";
    private const string BackIcon = "M15,5 L8,12 L15,19";

    private readonly ClipService _svc;
    private readonly WrapPanel _grid = new();
    private readonly WrapPanel _strip = new() { Margin = new Thickness(-4, 0, 0, 14) };
    private readonly TextBlock _title = Ui.Text("Mes clips", "H1");
    private readonly TextBlock _count = Ui.Text("", "Sub", 14);
    private readonly StackPanel _folderTools = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel _empty = new() { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 60, 0, 0), Visibility = Visibility.Collapsed };
    private readonly TextBlock _emptyTitle = Ui.Text("", "Body", 17);
    private readonly TextBlock _emptyText = Ui.Text("", "Sub");
    private readonly Canvas _dragLayer = new() { IsHitTestVisible = false };
    private readonly ScrollViewer _scroll;

    /// <summary>null = main folder, "★" = favorites, otherwise the folder path.</summary>
    private string? _view;
    private bool _dirty = true;
    private bool _selfChange;
    private readonly Dictionary<string, Border> _cards = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(FrameworkElement tile, string? target, TextBlock? count)> _dropTargets = new();

    /// <summary>true = the "Captures" page: screenshots only, no folders.</summary>
    private readonly bool _shots;

    public ClipsPage(ClipService svc, bool shots = false)
    {
        _svc = svc;
        _shots = shots;
        if (shots) _title.Text = "Captures";

        // ---- header ----
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 18) };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        actions.Children.Add(_folderTools);
        DockPanel.SetDock(actions, Dock.Right);
        header.Children.Add(actions);
        var titles = new StackPanel { Margin = new Thickness(0, 0, 16, 0) };
        _title.TextTrimming = TextTrimming.CharacterEllipsis;
        _title.TextWrapping = TextWrapping.NoWrap;
        titles.Children.Add(_title);
        _count.Margin = new Thickness(0, 4, 0, 0);
        titles.Children.Add(_count);
        header.Children.Add(titles);

        // ---- empty state ----
        _empty.Children.Add(Ui.Icon("M4,5 L20,5 L20,19 L4,19 Z M10,9 L15,12 L10,15 Z", 46, Ui.Brush("Surface3"), 1.6));
        _emptyTitle.HorizontalAlignment = HorizontalAlignment.Center;
        _emptyTitle.Margin = new Thickness(0, 16, 0, 4);
        _emptyTitle.FontWeight = FontWeights.SemiBold;
        _empty.Children.Add(_emptyTitle);
        _emptyText.HorizontalAlignment = HorizontalAlignment.Center;
        _emptyText.TextAlignment = TextAlignment.Center;
        _emptyText.MaxWidth = 420;
        _empty.Children.Add(_emptyText);

        var list = new StackPanel();
        var stripTitle = Ui.Text("DOSSIERS ET FAVORIS", "H2");
        stripTitle.Margin = new Thickness(2, 0, 0, 8);
        stripTitle.ToolTip = "Reste appuyé sur un clip, puis glisse-le sur un dossier pour le ranger.";
        if (!shots)
        {
            list.Children.Add(stripTitle);
            list.Children.Add(_strip);
        }
        var body = new Grid();
        body.Children.Add(_grid);
        body.Children.Add(_empty);
        list.Children.Add(body);
        _scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Margin = new Thickness(0, 0, -16, 0), Padding = new Thickness(0, 0, 16, 0) };

        var dock = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        dock.Children.Add(header);
        dock.Children.Add(_scroll);
        var root = new Grid();
        root.Children.Add(dock);
        root.Children.Add(_dragLayer);
        Content = root;

        Ui.Enter(titles, 0);
        // rebuilding every tile on each visit made page changes stutter: only reload when something changed
        Loaded += (_, _) => { if (_dirty) Reload(); };
        _svc.ClipSaved += OnSaved;
        _svc.ShotSaved += OnShot;
        _svc.SettingsChanged += OnSettings;
        ClipLibrary.Deleted += OnDeleted;
        ClipLibrary.Changed += OnLibraryChanged;
        _folder = svc.Settings.OutputFolder;

        MouseMove += OnDragMove;
        MouseLeftButtonUp += OnDragDrop;
        LostMouseCapture += (_, _) => { if (_drag != null && !_dropping) CancelDrag(); };
    }

    private string _folder;
    private string Root => _svc.Settings.OutputFolder;

    public void Detach()
    {
        _svc.ClipSaved -= OnSaved;
        _svc.ShotSaved -= OnShot;
        _svc.SettingsChanged -= OnSettings;
        ClipLibrary.Deleted -= OnDeleted;
        ClipLibrary.Changed -= OnLibraryChanged;
    }

    private void OnSaved(string _, bool __) { _dirty = true; if (IsLoaded) Reload(); }
    private void OnShot(string _) { _dirty = true; if (IsLoaded) Reload(); }

    private void OnLibraryChanged()
    {
        if (_selfChange) return;
        _dirty = true;
        if (IsLoaded) Reload();
    }

    private void OnSettings()
    {
        if (string.Equals(_folder, Root, StringComparison.OrdinalIgnoreCase)) return;
        _folder = Root;
        _view = null;
        _dirty = true;
        if (IsLoaded) Reload();
    }

    // ---------------- views ----------------

    private void ShowView(string? view)
    {
        if (_drag != null) return;
       
        _view = view;
        Reload();
        _scroll.ScrollToTop();
        Ui.Enter(_title, 0, 8, 260);
    }

    private void Reload()
    {
        _dirty = false;
        if (_view != null && _view != "★" && !Directory.Exists(_view)) _view = null;

        List<ClipItem> clips = _shots
            ? ClipLibrary.ListAll(Root).Where(c => c.IsImage).ToList()
            : (_view switch
            {
                null => ClipLibrary.List(Root),
                "★" => ClipLibrary.Favorites(Root),
                _ => ClipLibrary.List(_view),
            }).Where(c => !c.IsImage).ToList();

        _title.Text = _shots ? "Captures" : _view switch { null => "Mes clips", "★" => "Favoris", _ => System.IO.Path.GetFileName(_view) };
        BuildFolderTools();
        BuildStrip();

        _grid.Children.Clear();
        _cards.Clear();
        int i = 0;
        foreach (var c in clips)
        {
            var card = ClipCard.Build(c, small: false, onDelete: Delete);
            card.Margin = new Thickness(0, 0, 18, 22);
            _cards[c.Path] = card;
            if (!_shots) HookLongPress(card, c);
            _grid.Children.Add(card);
            Ui.Enter(card, Math.Min(i++, 16) * 35, 18, 380);
            _ = ClipLibrary.LoadAsync(c, _svc.FfmpegPath);
        }
        UpdateCount();
    }

    private void UpdateCount()
    {
        int n = _cards.Count;
        int shots = _cards.Keys.Count(p => p.EndsWith(".png", StringComparison.OrdinalIgnoreCase));
        int vids = n - shots;
        var parts = new List<string>();
        if (vids > 0) parts.Add(vids == 1 ? "1 clip" : $"{vids} clips");
        if (shots > 0) parts.Add(shots == 1 ? "1 capture" : $"{shots} captures");
        _count.Text = n == 0 ? "Rien pour le moment" : string.Join(" · ", parts);
        _empty.Visibility = n == 0 ? Visibility.Visible : Visibility.Collapsed;
        (_emptyTitle.Text, _emptyText.Text) = _shots
            ? ("Aucune capture pour l'instant", $"Appuie sur {Settings.HotkeyToText(_svc.Settings.ShotHotkey)} pour prendre une capture d'écran.")
            : _view switch
        {
            null => ("Aucun clip pour l'instant", $"Lance un jeu et appuie sur {Ui.HotkeyText(_svc.Settings)}, ou {Ui.RecordHotkeyText(_svc.Settings)} pour un enregistrement libre."),
            "★" => ("Pas encore de favoris", "Clique sur l'étoile d'un clip pour le retrouver ici."),
            _ => ("Ce dossier est vide", "Reste appuyé sur un clip, puis glisse-le ici."),
        };
        if (n == 0) Ui.Enter(_empty);
    }

    /// <summary>Folder view: rename / delete the folder.</summary>
    private void BuildFolderTools()
    {
        _folderTools.Children.Clear();
        if (_shots || _view == null || _view == "★") return;
        string folder = _view;
        var rename = Ui.IconButton("M4,20 L8,19 L19,8 L16,5 L5,16 Z M14,7 L17,10", "Renommer le dossier", () => RenameFolderInline(folder));
        rename.Margin = new Thickness(8, 0, 0, 0);
        var delete = Ui.IconButton("M5,7 L19,7 M10,7 L10,4.5 L14,4.5 L14,7 M7,7 L8,20 L16,20 L17,7", "Supprimer le dossier", () =>
            MainWindow.ConfirmFrom(this, $"Supprimer le dossier « {System.IO.Path.GetFileName(folder)} » ?",
                "Ses clips ne sont pas effacés : ils reviennent dans Mes clips.", "Supprimer", () =>
        {
            try
            {
                _selfChange = true;
                ClipLibrary.DeleteFolder(folder, Root);
            }
            catch (Exception ex) { Log.Write("Delete folder: " + ex.Message); }
            finally { _selfChange = false; }
            _view = null;
            Reload();
            (Window.GetWindow(this) as MainWindow)?.ShowToast("Dossier supprimé · ses clips sont revenus dans Mes clips", true);
        }), "Rec");
        delete.Margin = new Thickness(8, 0, 0, 0);
        _folderTools.Children.Add(rename);
        _folderTools.Children.Add(delete);
    }

    /// <summary>The row of collections: back, Favorites, folders. They are also drop targets.</summary>
    private void BuildStrip()
    {
        _strip.Children.Clear();
        _dropTargets.Clear();
        int i = 0;
        if (_view != null)
        {
            var back = Tile(BackIcon, "Retour", null, Ui.Brush("Text"), () => ShowView(null), out _);
            back.ToolTip = "Revenir à Mes clips (tu peux aussi y glisser un clip pour le sortir du dossier)";
            _dropTargets.Add((back, Root, null));
            AddTile(back, i++);
        }
        if (_view != "★")
        {
            var fav = Tile(ClipPreview.StarIcon, "Favoris", ClipLibrary.Favorites(Root).Count, ClipPreview.Gold, () => ShowView("★"), out var favCount, filled: true);
            _dropTargets.Add((fav, "★", favCount));
            AddTile(fav, i++);
        }
        foreach (var f in ClipLibrary.Folders(Root))
        {
            if (string.Equals(f, _view, StringComparison.OrdinalIgnoreCase)) continue;
            string folder = f;
            var tile = Tile(FolderIcon, System.IO.Path.GetFileName(f), ClipLibrary.CountIn(f), Ui.Brush("Accent"), () => ShowView(folder), out var count);
            _dropTargets.Add((tile, folder, count));
            AddTile(tile, i++);
        }
        if (_view == null)
        {
            var add = Tile(PlusIcon, "Nouveau dossier", null, Ui.Brush("SubText"), NewFolder, out _);
            add.Background = Brushes.Transparent;
            add.BorderBrush = Ui.Brush("Line");
            add.BorderThickness = new Thickness(1.5);
            AddTile(add, i++);
        }
    }

    private void AddTile(FrameworkElement tile, int index)
    {
        _strip.Children.Add(tile);
        Ui.Enter(tile, index * 30, 10, 300);
    }

    private Border Tile(string icon, string name, int? count, Brush color, Action click, out TextBlock? countText, bool filled = false)
    {
        var badge = new Grid { Width = 34, Height = 34 };
        badge.Children.Add(new Border { CornerRadius = new CornerRadius(10), Background = color, Opacity = 0.16 });
        var ic = Ui.Icon(icon, 17, color, 1.9);
        if (filled) ic.Fill = color;
        badge.Children.Add(ic);
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 4, 0) };
        var label = Ui.Text(name, "Body", 13.5);
        label.FontWeight = FontWeights.SemiBold;
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        label.TextWrapping = TextWrapping.NoWrap;
        label.MaxWidth = 150;
        texts.Children.Add(label);
        countText = null;
        if (count != null)
        {
            countText = Ui.Text(count == 1 ? "1 clip" : $"{count} clips", "Sub", 12);
            texts.Children.Add(countText);
        }
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(badge);
        row.Children.Add(texts);

        var hover = new Border { CornerRadius = new CornerRadius(14), Background = Brushes.White, Opacity = 0 };
        var ring = new Border { CornerRadius = new CornerRadius(14), BorderBrush = Ui.Brush("Accent"), BorderThickness = new Thickness(2), Opacity = 0, Tag = "ring" };
        var g = new Grid();
        g.Children.Add(hover);
        g.Children.Add(new Border { Padding = new Thickness(10, 9, 14, 9), Child = row });
        g.Children.Add(ring);
        var tile = new Border
        {
            Background = Ui.Brush("Surface"), CornerRadius = new CornerRadius(14), Margin = new Thickness(4), Child = g,
            Cursor = Cursors.Hand, MinWidth = 150, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform(1, 1),
        };
        tile.MouseEnter += (_, _) => { if (_drag == null) Ui.Animate(hover, OpacityProperty, 0.05, 150); };
        tile.MouseLeave += (_, _) => Ui.Animate(hover, OpacityProperty, 0, 220);
        tile.MouseLeftButtonUp += (_, e) => { if (_drag != null) return; e.Handled = true; click(); };
        return tile;
    }

    // ---------------- folders ----------------

    private void NewFolder()
    {
        try
        {
            _selfChange = true;
            var path = ClipLibrary.CreateFolder(Root, "Nouveau dossier");
            _selfChange = false;
            _view = null;
            Reload();
            RenameFolderInline(path);
        }
        catch (Exception ex) { _selfChange = false; Log.Write("New folder: " + ex.Message); }
    }

    /// <summary>Shows a name box over the folder's tile (or the page title in the folder view).</summary>
    private void RenameFolderInline(string folder)
    {
        var box = new TextBox
        {
            Text = System.IO.Path.GetFileName(folder), FontSize = 14, FontWeight = FontWeights.SemiBold, MinWidth = 220,
            Padding = new Thickness(8, 5, 8, 5), Background = Ui.Brush("Surface2"), Foreground = Ui.Brush("Text"),
            CaretBrush = Ui.Brush("Accent"), BorderBrush = Ui.Brush("Accent"), BorderThickness = new Thickness(1.5), SelectionBrush = Ui.Brush("Accent"),
        };
        var hint = Ui.Text("Nom du dossier · Entrée pour valider", "Sub", 12);
        hint.Margin = new Thickness(2, 6, 0, 0);
        var panel = new StackPanel { Margin = new Thickness(4, 4, 0, 14) };
        panel.Children.Add(box);
        panel.Children.Add(hint);
        var list = (StackPanel)_scroll.Content;
        list.Children.Insert(0, panel);
        Ui.Enter(panel, 0, 8, 240);
        bool done = false;
        void Finish(bool commit)
        {
            if (done) return;
            done = true;
            list.Children.Remove(panel);
            if (!commit) return;
            try
            {
                _selfChange = true;
                var to = ClipLibrary.RenameFolder(folder, box.Text);
                if (to != null && string.Equals(_view, folder, StringComparison.OrdinalIgnoreCase)) _view = to;
            }
            catch (Exception ex) { Log.Write("Rename folder: " + ex.Message); }
            finally { _selfChange = false; }
            Reload();
        }
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { e.Handled = true; Finish(true); }
            else if (e.Key == Key.Escape) { e.Handled = true; Finish(false); }
        };
        box.LostKeyboardFocus += (_, _) => Finish(true);
        Dispatcher.BeginInvoke(() => { box.Focus(); Keyboard.Focus(box); box.SelectAll(); }, System.Windows.Threading.DispatcherPriority.Input);
    }

    // ---------------- long press + drag to a folder ----------------

    private sealed class DragState
    {
        public required ClipItem Item;
        public required Border Card;
        public required Border Ghost;
        public required TranslateTransform Move;
        public required ScaleTransform Scale;
        public Point Grab;
        public FrameworkElement? Over;
    }

    private DragState? _drag;
    private bool _dropping;
    private System.Windows.Threading.DispatcherTimer? _hold;

    private const int HoldMs = 200;

    private void HookLongPress(Border card, ClipItem item)
    {
        Point start = default;
        var press = new ScaleTransform(1, 1);
        card.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (_drag != null) return;
            start = e.GetPosition(this);
            card.RenderTransformOrigin = new Point(0.5, 0.5);
            card.RenderTransform = press;
            // slow squeeze while holding: tells you something is about to happen
            Ui.Animate(press, ScaleTransform.ScaleXProperty, 0.96, HoldMs);
            Ui.Animate(press, ScaleTransform.ScaleYProperty, 0.96, HoldMs);
            _hold?.Stop();
            _hold = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(HoldMs) };
            _hold.Tick += (_, _) =>
            {
                _hold?.Stop();
                _hold = null;
                if (Mouse.LeftButton == MouseButtonState.Pressed) StartDrag(card, item, Mouse.GetPosition(this));
                else Release(press);
            };
            _hold.Start();
        };
        card.PreviewMouseMove += (_, e) =>
        {
            if (_hold == null || _drag != null) return;
            var p = e.GetPosition(this);
            // moving while the button is down picks the clip up right away (no need to wait)
            if (Math.Abs(p.X - start.X) + Math.Abs(p.Y - start.Y) > 6)
            {
                _hold.Stop(); _hold = null;
                if (e.LeftButton == MouseButtonState.Pressed) StartDrag(card, item, p);
                else Release(press);
            }
        };
        card.PreviewMouseLeftButtonUp += (_, _) =>
        {
            if (_hold != null) { _hold.Stop(); _hold = null; }
            if (_drag == null) Release(press);
        };
    }

    private static void Release(ScaleTransform press)
    {
        Ui.Animate(press, ScaleTransform.ScaleXProperty, 1, 220, Ui.Back);
        Ui.Animate(press, ScaleTransform.ScaleYProperty, 1, 220, Ui.Back);
    }

    private void StartDrag(Border card, ClipItem item, Point at)
    {
        if (_dropTargets.Count == 0)
        {
            (Window.GetWindow(this) as MainWindow)?.ShowToast("Crée d'abord un dossier avec « Nouveau dossier »", false);
            if (card.RenderTransform is ScaleTransform st) Release(st);
            return;
        }
       
        const double w = 176, h = 99;
        var img = new Grid { Width = w, Height = h, Background = Ui.Brush("Surface3") };
        if (item.Thumb != null) img.Children.Add(new Image { Source = item.Thumb, Stretch = Stretch.UniformToFill });
        img.Clip = new RectangleGeometry(new Rect(0, 0, w, h), 12, 12);
        var ghost = new Border
        {
            Child = img, CornerRadius = new CornerRadius(12), BorderBrush = Ui.Brush("Accent"), BorderThickness = new Thickness(2),
            Effect = new DropShadowEffect { BlurRadius = 30, ShadowDepth = 10, Opacity = 0.55, Color = Colors.Black },
        };
        var move = new TranslateTransform(at.X - w / 2, at.Y - h / 2);
        var scale = new ScaleTransform(0.9, 0.9, w / 2, h / 2);
        var tg = new TransformGroup();
        tg.Children.Add(scale);
        tg.Children.Add(move);
        ghost.RenderTransform = tg;
        _dragLayer.Children.Add(ghost);
        var spring = new ElasticEase { Oscillations = 1, Springiness = 5, EasingMode = EasingMode.EaseOut };
        Ui.Animate(scale, ScaleTransform.ScaleXProperty, 1.06, 420, spring);
        Ui.Animate(scale, ScaleTransform.ScaleYProperty, 1.06, 420, spring);
        Ui.Animate(card, OpacityProperty, 0.3, 200);
        _drag = new DragState { Item = item, Card = card, Ghost = ghost, Move = move, Scale = scale, Grab = new Point(w / 2, h / 2) };
        CaptureMouse();
    }

    private void OnDragMove(object sender, MouseEventArgs e)
    {
        if (_drag == null || _dropping) return;
        var p = e.GetPosition(this);
        _drag.Move.X = p.X - _drag.Grab.X;
        _drag.Move.Y = p.Y - _drag.Grab.Y;
        var over = TargetAt(p);
        if (over != _drag.Over)
        {
            if (_drag.Over != null) Highlight(_drag.Over, false);
            if (over != null) { Highlight(over, true); }
            _drag.Over = over;
        }
    }

    private FrameworkElement? TargetAt(Point p)
    {
        foreach (var (tile, _, _) in _dropTargets)
        {
            if (!tile.IsVisible) continue;
            var r = tile.TransformToAncestor(this).TransformBounds(new Rect(tile.RenderSize));
            r.Inflate(6, 6);
            if (r.Contains(p)) return tile;
        }
        return null;
    }

    private static void Highlight(FrameworkElement tile, bool on)
    {
        var st = (ScaleTransform)tile.RenderTransform;
        Ui.Animate(st, ScaleTransform.ScaleXProperty, on ? 1.08 : 1, 260, Ui.Back);
        Ui.Animate(st, ScaleTransform.ScaleYProperty, on ? 1.08 : 1, 260, Ui.Back);
        if (((Border)tile).Child is Grid g && g.Children.OfType<Border>().FirstOrDefault(b => Equals(b.Tag, "ring")) is { } ring)
            Ui.Animate(ring, OpacityProperty, on ? 1 : 0, 160);
    }

    private void OnDragDrop(object sender, MouseButtonEventArgs e)
    {
        if (_drag == null || _dropping) return;
        e.Handled = true;
        var d = _drag;
        var target = d.Over != null ? _dropTargets.First(t => t.tile == d.Over) : default;
        if (d.Over == null || target.target == null) { CancelDrag(); return; }

        _dropping = true;
        ReleaseMouseCapture();
        Highlight(d.Over, false);
        // the ghost dives into the folder
        var r = d.Over.TransformToAncestor(this).TransformBounds(new Rect(d.Over.RenderSize));
        double tx = r.Left + 24 - d.Grab.X, ty = r.Top + r.Height / 2 - d.Grab.Y;
        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        Ui.Animate(d.Move, TranslateTransform.XProperty, tx, 280, ease);
        Ui.Animate(d.Move, TranslateTransform.YProperty, ty, 280, ease);
        Ui.Animate(d.Scale, ScaleTransform.ScaleXProperty, 0.12, 280, ease);
        Ui.Animate(d.Scale, ScaleTransform.ScaleYProperty, 0.12, 280, ease);
        Ui.Animate(d.Ghost, OpacityProperty, 0, 280, ease, done: () =>
        {
            _dragLayer.Children.Remove(d.Ghost);
            Ui.Pop(d.Over!, 1.12);

            Apply(d, target.target!, target.count);
            _drag = null;
            _dropping = false;
        });
    }

    private void Apply(DragState d, string target, TextBlock? count)
    {
        try
        {
            _selfChange = true;
            if (target == "★")
            {
                if (!d.Item.IsFavorite) ClipLibrary.SetFavorite(d.Item, true);
                Ui.Animate(d.Card, OpacityProperty, 1, 200);
                if (d.Card.RenderTransform is ScaleTransform st) Release(st);
                if (count != null) count.Text = $"{ClipLibrary.Favorites(Root).Count} clips";
                return;
            }
            if (ClipLibrary.MoveTo(d.Item, target) == null)
            {
                Ui.Animate(d.Card, OpacityProperty, 1, 200);
                return;
            }
            if (count != null) { int n = ClipLibrary.CountIn(target); count.Text = n == 1 ? "1 clip" : $"{n} clips"; }
            if (_view == "★") Reload(); // still a favorite, just stored elsewhere now
            else RemoveCard(d.Item.Path);
        }
        catch (Exception ex)
        {
            Log.Write("Move clip: " + ex.Message);
            Ui.Animate(d.Card, OpacityProperty, 1, 200);
            (Window.GetWindow(this) as MainWindow)?.ShowToast("Impossible de déplacer ce clip", false);
        }
        finally { _selfChange = false; }
    }

    private void CancelDrag()
    {
        var d = _drag;
        if (d == null) return;
        _dropping = true;
        if (IsMouseCaptured) ReleaseMouseCapture();
        if (d.Over != null) Highlight(d.Over, false);
        // fly back to where it came from
        var home = d.Card.TransformToAncestor(this).Transform(new Point(0, 0));
        Ui.Animate(d.Move, TranslateTransform.XProperty, home.X - 4, 300, Ui.Out);
        Ui.Animate(d.Move, TranslateTransform.YProperty, home.Y - 2, 300, Ui.Out);
        Ui.Animate(d.Scale, ScaleTransform.ScaleXProperty, 1.36, 300, Ui.Out);
        Ui.Animate(d.Scale, ScaleTransform.ScaleYProperty, 1.36, 300, Ui.Out);
        Ui.Animate(d.Ghost, OpacityProperty, 0, 300, Ui.Out, done: () =>
        {
            _dragLayer.Children.Remove(d.Ghost);
            _drag = null;
            _dropping = false;
        });
        Ui.Animate(d.Card, OpacityProperty, 1, 260);
        if (d.Card.RenderTransform is ScaleTransform st) Release(st);
    }

    // ---------------- delete ----------------

    private void Delete(ClipItem item, Border card) =>
        MainWindow.ConfirmFrom(this, item.IsImage ? "Supprimer cette capture ?" : "Supprimer ce clip ?",
            $"« {item.Title} » ira dans la corbeille de Windows.", "Supprimer", () =>
            {
                try { ClipLibrary.Delete(item); }
                catch (Exception ex) { Log.Write("Delete: " + ex.Message); }
            });

    /// <summary>A clip was deleted (here or from the preview): shrink its tile away.</summary>
    private void OnDeleted(string path) => RemoveCard(path);

    private void RemoveCard(string path)
    {
        if (!_cards.Remove(path, out var card)) return;
        var st = new ScaleTransform(1, 1);
        card.RenderTransformOrigin = new Point(0.5, 0.5);
        card.RenderTransform = st;
        card.IsHitTestVisible = false;
        Ui.Animate(st, ScaleTransform.ScaleXProperty, 0.8, 220);
        Ui.Animate(st, ScaleTransform.ScaleYProperty, 0.8, 220);
        Ui.Animate(card, OpacityProperty, 0, 220, done: () =>
        {
            _grid.Children.Remove(card);
            UpdateCount();
        });
    }

    private void OpenFolder()
    {
        string dir = _view is null or "★" ? Root : _view;
        Directory.CreateDirectory(dir);
        Process.Start("explorer.exe", $"\"{dir}\"");
    }
}
