using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using Path = System.Windows.Shapes.Path;

namespace Clipr.UI;

/// <summary>
/// Gallery of clips. Folders are tiles like the videos (real folders on disk, any depth):
/// drag a video onto a folder to file it, onto another video to make a folder with both,
/// a folder onto a folder to put it inside, or onto "back" to take it out.
/// </summary>
public sealed class ClipsPage : UserControl
{
    private const string FolderIcon = "M3,7 L9,7 L11,9 L21,9 L21,19 L3,19 Z";
    private const string PlusIcon = "M12,5 L12,19 M5,12 L19,12";
    private const string BackIcon = "M15,5 L8,12 L15,19";
    private const string PencilIcon = "M4,20 L8,19 L19,8 L16,5 L5,16 Z M14,7 L17,10";
    private const string TrashIcon = "M5,7 L19,7 M10,7 L10,4.5 L14,4.5 L14,7 M7,7 L8,20 L16,20 L17,7";
    private const double TileW = 240, TileH = 135;
    private const int HoldMs = 250;

    private readonly ClipService _svc;
    private readonly bool _shots;
    private readonly WrapPanel _grid = new();
    private readonly TranslateTransform _gridMove = new();
    private readonly TextBlock _title = Ui.Text("Mes clips", "H1");
    private readonly TextBlock _count = Ui.Text("", "Sub", 14);
    private readonly StackPanel _titles = new() { Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _back;
    private readonly StackPanel _tools = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel _empty = new() { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 60, 0, 0), Visibility = Visibility.Collapsed };
    private readonly TextBlock _emptyTitle = Ui.Text("", "Body", 17);
    private readonly TextBlock _emptyText = Ui.Text("", "Sub");
    private readonly Canvas _dragLayer = new() { IsHitTestVisible = false };
    private readonly Border _dropRing;
    private readonly Border _dropHint;
    private readonly TextBlock _dropHintText = new() { FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White };
    private readonly ScrollViewer _scroll;

    /// <summary>null = main folder, "★" = favorites, otherwise a folder path.</summary>
    private string? _view;
    private bool _dirty = true;
    private bool _selfChange;
    private string _folder;

    private enum Kind { Clip, Folder, Favorites, Back }
    private sealed record Target(FrameworkElement Element, Kind Kind, string? Path, ClipItem? Clip);
    private readonly Dictionary<string, Border> _cards = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Target> _targets = new();

    public ClipsPage(ClipService svc, bool shots = false)
    {
        _svc = svc;
        _shots = shots;
        _folder = svc.Settings.OutputFolder;

        // ---- header: [back] title · tools ----
        _back = Ui.IconButton(BackIcon, "Retour", GoUp);
        _back.Margin = new Thickness(0, 0, 14, 0);
        _back.Visibility = Visibility.Collapsed;
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 20) };
        DockPanel.SetDock(_back, Dock.Left);
        header.Children.Add(_back);
        DockPanel.SetDock(_tools, Dock.Right);
        header.Children.Add(_tools);
        _title.TextTrimming = TextTrimming.CharacterEllipsis;
        _title.TextWrapping = TextWrapping.NoWrap;
        _titles.Children.Add(_title);
        _count.Margin = new Thickness(0, 4, 0, 0);
        _count.TextTrimming = TextTrimming.CharacterEllipsis;
        _count.TextWrapping = TextWrapping.NoWrap;
        _titles.Children.Add(_count);
        header.Children.Add(_titles);

        // ---- empty state ----
        _empty.Children.Add(Ui.Icon(shots ? ClipCard.ShotIcon : "M4,5 L20,5 L20,19 L4,19 Z M10,9 L15,12 L10,15 Z", 46, Ui.Brush("Surface3"), 1.6));
        _emptyTitle.HorizontalAlignment = HorizontalAlignment.Center;
        _emptyTitle.Margin = new Thickness(0, 16, 0, 4);
        _emptyTitle.FontWeight = FontWeights.SemiBold;
        _empty.Children.Add(_emptyTitle);
        _emptyText.HorizontalAlignment = HorizontalAlignment.Center;
        _emptyText.TextAlignment = TextAlignment.Center;
        _emptyText.MaxWidth = 420;
        _empty.Children.Add(_emptyText);

        var body = new Grid { RenderTransform = _gridMove };
        body.Children.Add(_grid);
        body.Children.Add(_empty);
        _scroll = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Margin = new Thickness(0, 0, -16, 0), Padding = new Thickness(0, 0, 16, 0) };

        // ---- drop feedback: a ring around the target and a small label ----
        _dropRing = new Border
        {
            CornerRadius = new CornerRadius(14), BorderBrush = Ui.Brush("Accent"), BorderThickness = new Thickness(2.5), Opacity = 0,
            Background = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)),
        };
        _dropHint = new Border
        {
            CornerRadius = new CornerRadius(8), Background = Ui.Brush("Accent"), Padding = new Thickness(9, 4, 9, 5), Opacity = 0, Child = _dropHintText,
        };
        _dragLayer.Children.Add(_dropRing);
        _dragLayer.Children.Add(_dropHint);

        var dock = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        dock.Children.Add(header);
        dock.Children.Add(_scroll);
        var root = new Grid();
        root.Children.Add(dock);
        root.Children.Add(_dragLayer);
        Content = root;

        Ui.Enter(_titles, 0);
        // rebuilding every tile on each visit made page changes stutter: only reload when something changed
        Loaded += (_, _) => { if (_dirty) Reload(); };
        _svc.ClipSaved += OnSaved;
        _svc.ShotSaved += OnShot;
        _svc.SettingsChanged += OnSettings;
        ClipLibrary.Deleted += OnDeleted;
        ClipLibrary.Changed += OnLibraryChanged;

        MouseMove += OnDragMove;
        MouseLeftButtonUp += OnDragDrop;
        LostMouseCapture += (_, _) => { if (_drag != null && !_dropping) CancelDrag(); };
    }

    private string Clips => _svc.Settings.OutputFolder;
    /// <summary>Top of this page: the clips folder, or its Captures folder for screenshots.</summary>
    private string Root => _shots ? ClipLibrary.ShotsDir(Clips) : Clips;
    private bool Want(ClipItem c) => _shots ? c.IsImage : !c.IsImage;
    private string Current => _view is null or "★" ? Root : _view;

    public void Detach()
    {
        _svc.ClipSaved -= OnSaved;
        _svc.ShotSaved -= OnShot;
        _svc.SettingsChanged -= OnSettings;
        ClipLibrary.Deleted -= OnDeleted;
        ClipLibrary.Changed -= OnLibraryChanged;
    }

    private void OnSaved(string _, bool __) { _dirty = true; if (IsLoaded) Reload(); }
    private void OnShot(string _) { if (!_shots) return; _dirty = true; if (IsLoaded) Reload(); }

    private void OnLibraryChanged()
    {
        if (_selfChange) return;
        _dirty = true;
        if (IsLoaded) Reload();
    }

    private void OnSettings()
    {
        if (string.Equals(_folder, Clips, StringComparison.OrdinalIgnoreCase)) return;
        _folder = Clips;
        _view = null;
        _dirty = true;
        if (IsLoaded) Reload();
    }

    // ---------------- navigation ----------------

    private void ShowView(string? view, bool forward)
    {
        if (_drag != null) return;
        _view = view;
        Reload();
        _scroll.ScrollToTop();
        // slide in from the side we're going to
        Ui.Animate(_gridMove, TranslateTransform.XProperty, 0, 340, Ui.Out, 0, forward ? 36 : -36);
        Ui.Enter(_titles, 0, 6, 260);
    }

    private string? ParentView()
    {
        if (_view is null or "★") return null;
        var parent = System.IO.Path.GetDirectoryName(_view.TrimEnd('\\', '/'));
        return parent == null || string.Equals(parent.TrimEnd('\\', '/'), Root.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase) ? null : parent;
    }

    private void GoUp() => ShowView(ParentView(), forward: false);

    private void Reload()
    {
        _dirty = false;
        if (_view != null && _view != "★" && !Directory.Exists(_view)) _view = null;

        _title.Text = _view switch { null => _shots ? "Captures" : "Mes clips", "★" => "Favoris", _ => System.IO.Path.GetFileName(_view) };
        _back.Visibility = _view == null ? Visibility.Collapsed : Visibility.Visible;
        BuildTools();

        _grid.Children.Clear();
        _cards.Clear();
        _targets.Clear();
        if (_view != null) _targets.Add(new Target(_back, Kind.Back, null, null));
        int i = 0;

        if (_shots) Directory.CreateDirectory(Root);
        if (_view == null && !_shots)
        {
            var favs = ClipLibrary.Favorites(Root).Where(c => !c.IsImage).ToList();
            if (favs.Count > 0) AddTile(FolderTile(null, "Favoris", favs, 0, favorites: true), i++, new Target(null!, Kind.Favorites, "★", null));
        }
        if (_view != "★")
            foreach (var f in ClipLibrary.Folders(Current))
            {
                var (items, subs) = ClipLibrary.Peek(f);
                var tile = FolderTile(f, System.IO.Path.GetFileName(f), items.Where(Want).ToList(), subs);
                _cards[f] = tile;
                AddTile(tile, i++, new Target(null!, Kind.Folder, f, null));
            }

        var clips = (_view == "★" ? ClipLibrary.Favorites(Root) : ClipLibrary.List(Current)).Where(Want);
        foreach (var c in clips) AddClip(c, i++, draggable: _view != "★");
        UpdateCount();
    }

    private void AddClip(ClipItem c, int index, bool draggable)
    {
        var card = ClipCard.Build(c, small: false, onDelete: Delete);
        card.Margin = new Thickness(0, 0, 18, 22);
        _cards[c.Path] = card;
        if (draggable)
        {
            HookDrag(card, c, null);
            _targets.Add(new Target(card, Kind.Clip, c.Path, c));
        }
        _grid.Children.Add(card);
        Ui.Enter(card, Math.Min(index, 16) * 30, 16, 360);
        _ = ClipLibrary.LoadAsync(c, _svc.FfmpegPath);
    }

    private void AddTile(Border tile, int index, Target t)
    {
        _targets.Add(t with { Element = tile });
        _grid.Children.Add(tile);
        Ui.Enter(tile, Math.Min(index, 16) * 30, 16, 360);
    }

    private void UpdateCount()
    {
        int vids = _cards.Keys.Count(p => File.Exists(p) && !p.EndsWith(".png", StringComparison.OrdinalIgnoreCase));
        int shots = _cards.Keys.Count(p => p.EndsWith(".png", StringComparison.OrdinalIgnoreCase));
        int folders = _cards.Keys.Count(Directory.Exists);
        var parts = new List<string>();
        if (_view is not null and not "★") parts.Add(Breadcrumb());
        if (folders > 0) parts.Add(folders == 1 ? "1 dossier" : $"{folders} dossiers");
        if (vids > 0) parts.Add(vids == 1 ? "1 clip" : $"{vids} clips");
        if (shots > 0) parts.Add(shots == 1 ? "1 capture" : $"{shots} captures");
        int n = _cards.Count;
        _count.Text = parts.Count == 0 ? "Rien pour le moment" : string.Join(" · ", parts);
        _empty.Visibility = _grid.Children.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        (_emptyTitle.Text, _emptyText.Text) = _shots && _view == null
            ? ("Aucune capture pour l'instant", $"Appuie sur {Settings.HotkeyToText(_svc.Settings.ShotHotkey)} pour prendre une capture d'écran.")
            : _view switch
            {
                null => ("Aucun clip pour l'instant", $"Lance un jeu et appuie sur {Ui.HotkeyText(_svc.Settings)}, ou {Ui.RecordHotkeyText(_svc.Settings)} pour un enregistrement libre."),
                "★" => ("Pas encore de favoris", "Clique sur l'étoile d'un clip pour le retrouver ici."),
                _ => ("Ce dossier est vide", "Glisse un clip sur le bouton Retour pour le sortir, ou ici depuis Mes clips."),
            };
        if (_empty.Visibility == Visibility.Visible) Ui.Enter(_empty);
    }

    /// <summary>"Mes clips › Jeux" for a folder inside another.</summary>
    private string Breadcrumb()
    {
        var names = new List<string>();
        for (var d = System.IO.Path.GetDirectoryName(_view!.TrimEnd('\\', '/'));
             d != null && ClipLibrary.IsInside(d, Root) && !string.Equals(d.TrimEnd('\\', '/'), Root.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
             d = System.IO.Path.GetDirectoryName(d))
            names.Insert(0, System.IO.Path.GetFileName(d));
        names.Insert(0, _shots ? "Captures" : "Mes clips");
        return string.Join(" › ", names);
    }

    private void BuildTools()
    {
        _tools.Children.Clear();
        if (_view == "★") return;
        if (_view != null)
        {
            string folder = _view;
            var rename = Ui.IconButton(PencilIcon, "Renommer", () => EditName(_title, folder, isPageTitle: true));
            rename.Margin = new Thickness(8, 0, 0, 0);
            _tools.Children.Add(rename);
            var delete = Ui.IconButton(TrashIcon, "Supprimer le dossier", () => DeleteFolder(folder), "Rec");
            delete.Margin = new Thickness(8, 0, 0, 0);
            _tools.Children.Add(delete);
        }
        var add = Ui.IconButton(PlusIcon, "Nouveau dossier", NewFolder);
        add.Margin = new Thickness(8, 0, 0, 0);
        _tools.Children.Add(add);
    }

    // ---------------- folder tile (same shape as a video) ----------------

    // folder colors, like the Windows folder icon
    private static readonly Color FolderBack1 = Color.FromRgb(0xE0, 0xA1, 0x2B), FolderBack2 = Color.FromRgb(0xC7, 0x86, 0x14);
    private static readonly Color FolderFront1 = Color.FromRgb(0xFF, 0xD8, 0x6B), FolderFront2 = Color.FromRgb(0xF5, 0xB7, 0x3B);

    /// <summary>A folder drawn like the Windows one: back with a tab, previews peeking out, front flap that opens on hover.</summary>
    private Border FolderTile(string? path, string name, List<ClipItem> videos, int subFolders, bool favorites = false)
    {
        var canvas = new Canvas { Width = TileW, Height = TileH, ClipToBounds = false };

        // back panel with its tab
        var back = new Path
        {
            Data = Geometry.Parse("M14,16 Q14,8 22,8 L84,8 Q90,8 94,13 L100,21 L218,21 Q226,21 226,29 L226,125 Q226,131 220,131 L20,131 Q14,131 14,125 Z"),
            Fill = new LinearGradientBrush(FolderBack1, FolderBack2, 90),
        };
        canvas.Children.Add(back);

        // what's inside peeks out: up to two previews (or blank sheets)
        var papers = new Canvas();
        var paperMove = new TranslateTransform();
        papers.RenderTransform = paperMove;
        var preview = videos.Take(2).ToList();
        for (int i = 0; i < 2; i++)
        {
            var sheet = new Border
            {
                Width = 150, Height = 88, CornerRadius = new CornerRadius(6), BorderBrush = new SolidColorBrush(Color.FromArgb(60, 0, 0, 0)), BorderThickness = new Thickness(1),
                Background = i == 0 ? new SolidColorBrush(Color.FromRgb(0xEE, 0xEE, 0xF2)) : Brushes.White, ClipToBounds = true,
                RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new RotateTransform(i == 0 ? -5 : 3),
            };
            int pi = preview.Count == 2 ? i : (preview.Count == 1 && i == 1 ? 0 : -1);
            if (pi >= 0)
            {
                var img = new Image { Stretch = Stretch.UniformToFill };
                img.SetBinding(Image.SourceProperty, new System.Windows.Data.Binding(nameof(ClipItem.Thumb)) { Source = preview[pi] });
                sheet.Child = img;
            }
            Canvas.SetLeft(sheet, i == 0 ? 36 : 54);
            Canvas.SetTop(sheet, i == 0 ? 20 : 27);
            papers.Children.Add(sheet);
        }
        canvas.Children.Add(papers);
        foreach (var c in preview) _ = ClipLibrary.LoadAsync(c, _svc.FfmpegPath);

        // front flap
        var front = new Border
        {
            Width = 212, Height = 74, CornerRadius = new CornerRadius(7),
            Background = new LinearGradientBrush(FolderFront1, FolderFront2, 90),
            BorderBrush = new LinearGradientBrush(Color.FromArgb(150, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90), BorderThickness = new Thickness(0, 1.5, 0, 0),
            RenderTransformOrigin = new Point(0.5, 1),
            Effect = new DropShadowEffect { BlurRadius = 10, ShadowDepth = 2, Direction = 90, Opacity = 0.35, Color = Colors.Black },
        };
        var flap = new SkewTransform();
        var flapScale = new ScaleTransform(1, 1);
        var ftg = new TransformGroup();
        ftg.Children.Add(flapScale);
        ftg.Children.Add(flap);
        front.RenderTransform = ftg;
        Canvas.SetLeft(front, 14);
        Canvas.SetTop(front, 58);

        var frontContent = new Grid();
        int total = videos.Count + subFolders;
        if (favorites)
            frontContent.Children.Add(new Path { Data = Geometry.Parse(ClipPreview.StarIcon), Fill = Brushes.White, Stretch = Stretch.Uniform, Width = 30, Height = 30, Opacity = 0.9 });
        if (total > 0)
            frontContent.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(70, 120, 70, 0)), CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 2, 8, 3),
                Margin = new Thickness(10), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
                Child = new TextBlock { Text = total.ToString(), Foreground = Brushes.White, FontSize = 12, FontWeight = FontWeights.Bold },
            });
        front.Child = frontContent;
        canvas.Children.Add(front);

        var thumbStack = new Grid { Width = TileW, Height = TileH };
        thumbStack.Children.Add(canvas);
        var lift = new TranslateTransform();
        thumbStack.RenderTransform = lift;

        var info = new DockPanel { Margin = new Thickness(4, 9, 4, 0) };
        var sub = Ui.Text(Describe(videos.Count, subFolders, _shots), "Sub", 12);
        DockPanel.SetDock(sub, Dock.Right);
        info.Children.Add(sub);
        var title = Ui.Text(name, "Body", 13.5);
        title.FontWeight = FontWeights.SemiBold;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        title.TextWrapping = TextWrapping.NoWrap;
        info.Children.Add(title);

        var stack = new StackPanel();
        stack.Children.Add(thumbStack);
        stack.Children.Add(info);
        var card = new Border { Child = stack, Width = TileW, Margin = new Thickness(0, 0, 18, 22), Cursor = Cursors.Hand, Background = Brushes.Transparent, Tag = title };

        card.MouseEnter += (_, _) =>
        {
            if (_drag != null) return;
            // the folder opens a little: the flap tilts, what's inside rises
            Ui.Animate(lift, TranslateTransform.YProperty, -3, 250);
            Ui.Animate(flap, SkewTransform.AngleXProperty, -8, 300, Ui.Back);
            Ui.Animate(flapScale, ScaleTransform.ScaleYProperty, 0.9, 300, Ui.Back);
            Ui.Animate(paperMove, TranslateTransform.YProperty, -9, 320, Ui.Back);
        };
        card.MouseLeave += (_, _) =>
        {
            Ui.Animate(lift, TranslateTransform.YProperty, 0, 250);
            Ui.Animate(flap, SkewTransform.AngleXProperty, 0, 260);
            Ui.Animate(flapScale, ScaleTransform.ScaleYProperty, 1, 260);
            Ui.Animate(paperMove, TranslateTransform.YProperty, 0, 260);
        };
        card.MouseLeftButtonUp += (_, e) =>
        {
            if (_drag != null || e.Handled) return;
            e.Handled = true;
            ShowView(favorites ? "★" : path, forward: true);
        };
        if (path != null) HookDrag(card, null, path);
        return card;
    }

    private static string Describe(int videos, int folders, bool shots)
    {
        var parts = new List<string>();
        string one = shots ? "capture" : "clip";
        if (folders > 0) parts.Add(folders == 1 ? "1 dossier" : $"{folders} dossiers");
        if (videos > 0 || folders == 0) parts.Add(videos switch { 0 => "vide", 1 => "1 " + one, _ => $"{videos} {one}s" });
        return string.Join(" · ", parts);
    }

    // ---------------- folders ----------------

    private void NewFolder()
    {
        try
        {
            _selfChange = true;
            var path = ClipLibrary.CreateFolder(Current, "Nouveau dossier");
            _selfChange = false;
            Reload();
            RenameTile(path);
        }
        catch (Exception ex) { _selfChange = false; Log.Write("New folder: " + ex.Message); }
    }

    /// <summary>Puts the cursor in the name of a folder tile.</summary>
    private void RenameTile(string folder)
    {
        if (!_cards.TryGetValue(folder, out var card) || card.Tag is not TextBlock name) return;
        Ui.Pop(card, 1.06);
        card.BringIntoView();
        EditName(name, folder, isPageTitle: false);
    }

    /// <summary>Swaps a name for a text box in place; Enter keeps it, Esc cancels.</summary>
    private void EditName(TextBlock label, string folder, bool isPageTitle)
    {
        if (label.Parent is not Panel parent) return;
        var box = new TextBox
        {
            Text = System.IO.Path.GetFileName(folder), FontSize = label.FontSize, FontWeight = FontWeights.SemiBold, MinWidth = isPageTitle ? 260 : 120,
            Padding = new Thickness(4, 1, 4, 1), Background = Ui.Brush("Surface2"), Foreground = Ui.Brush("Text"),
            CaretBrush = Ui.Brush("Accent"), BorderBrush = Ui.Brush("Accent"), BorderThickness = new Thickness(1.5), SelectionBrush = Ui.Brush("Accent"),
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        int index = parent.Children.IndexOf(label);
        label.Visibility = Visibility.Collapsed;
        parent.Children.Insert(index, box);
        bool done = false;
        void Finish(bool commit)
        {
            if (done) return;
            done = true;
            parent.Children.Remove(box);
            label.Visibility = Visibility.Visible;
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
        box.MouseLeftButtonUp += (_, e) => e.Handled = true;
        Dispatcher.BeginInvoke(() => { box.Focus(); Keyboard.Focus(box); box.SelectAll(); }, System.Windows.Threading.DispatcherPriority.Input);
    }

    private void DeleteFolder(string folder) =>
        MainWindow.ConfirmFrom(this, $"Supprimer le dossier « {System.IO.Path.GetFileName(folder)} » ?",
            "Ce qu'il contient n'est pas effacé : ça remonte d'un niveau.", "Supprimer", () =>
            {
                var up = ParentView();
                try
                {
                    _selfChange = true;
                    ClipLibrary.DeleteFolder(folder);
                }
                catch (Exception ex) { Log.Write("Delete folder: " + ex.Message); }
                finally { _selfChange = false; }
                ShowView(up, forward: false);
                (Window.GetWindow(this) as MainWindow)?.ShowToast("Dossier supprimé · son contenu est remonté d'un niveau", true);
            });

    // ---------------- drag & drop ----------------

    private sealed class DragState
    {
        public ClipItem? Clip;
        public string? Folder;
        public required Border Card;
        public required FrameworkElement Ghost;
        public required TranslateTransform Move;
        public required ScaleTransform Scale;
        public Point Grab;
        public Target? Over;
    }

    private DragState? _drag;
    private bool _dropping;
    private System.Windows.Threading.DispatcherTimer? _hold;

    /// <summary>Hold still a moment, or just move while the button is down, to pick a tile up.</summary>
    private void HookDrag(Border card, ClipItem? clip, string? folder)
    {
        Point start = default;
        bool armed = false;
        card.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (_drag != null || e.OriginalSource is TextBox) return;
            start = e.GetPosition(this);
            armed = true;
            _hold?.Stop();
            _hold = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(HoldMs) };
            _hold.Tick += (_, _) =>
            {
                _hold?.Stop();
                _hold = null;
                if (armed && Mouse.LeftButton == MouseButtonState.Pressed) { armed = false; StartDrag(card, clip, folder, Mouse.GetPosition(this)); }
            };
            _hold.Start();
        };
        card.PreviewMouseMove += (_, e) =>
        {
            if (!armed || _drag != null) return;
            if (e.LeftButton != MouseButtonState.Pressed) { armed = false; return; }
            var p = e.GetPosition(this);
            if (Math.Abs(p.X - start.X) + Math.Abs(p.Y - start.Y) > 6)
            {
                armed = false;
                _hold?.Stop(); _hold = null;
                StartDrag(card, clip, folder, p);
            }
        };
        card.PreviewMouseLeftButtonUp += (_, _) => { armed = false; _hold?.Stop(); _hold = null; };
    }

    private void StartDrag(Border card, ClipItem? clip, string? folder, Point at)
    {
        // the ghost is a snapshot of the tile itself (taken before the tile fades)
        double w = card.ActualWidth, h = card.ActualHeight;
        var dpi = VisualTreeHelper.GetDpi(card);
        var shot = new System.Windows.Media.Imaging.RenderTargetBitmap(
            Math.Max(1, (int)Math.Ceiling(w * dpi.DpiScaleX)), Math.Max(1, (int)Math.Ceiling(h * dpi.DpiScaleY)),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen()) dc.DrawRectangle(new VisualBrush(card), null, new Rect(0, 0, w, h));
        shot.Render(dv);
        shot.Freeze();
        var ghost = new System.Windows.Shapes.Rectangle
        {
            Width = w, Height = h, Fill = new ImageBrush(shot),
            Effect = new DropShadowEffect { BlurRadius = 30, ShadowDepth = 10, Opacity = 0.55, Color = Colors.Black },
            Opacity = 0.95,
        };
        var origin = card.TransformToAncestor(this).Transform(new Point(0, 0));
        var grab = new Point(at.X - origin.X, at.Y - origin.Y);
        var move = new TranslateTransform(origin.X, origin.Y);
        var scale = new ScaleTransform(1, 1, grab.X, grab.Y);
        var tg = new TransformGroup();
        tg.Children.Add(scale);
        tg.Children.Add(move);
        ghost.RenderTransform = tg;
        _dragLayer.Children.Add(ghost);
        var spring = new ElasticEase { Oscillations = 1, Springiness = 5, EasingMode = EasingMode.EaseOut };
        Ui.Animate(scale, ScaleTransform.ScaleXProperty, 0.8, 380, spring);
        Ui.Animate(scale, ScaleTransform.ScaleYProperty, 0.8, 380, spring);
        Ui.Animate(card, OpacityProperty, 0.25, 180);
        _drag = new DragState { Clip = clip, Folder = folder, Card = card, Ghost = ghost, Move = move, Scale = scale, Grab = grab };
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
            _drag.Over = over;
            ShowRing(over);
        }
    }

    private bool Accepts(Target t)
    {
        var d = _drag!;
        if (t.Element == d.Card) return false;
        return t.Kind switch
        {
            Kind.Clip => d.Clip != null,                                    // two clips -> new folder
            Kind.Favorites => d.Clip != null,
            Kind.Folder => d.Folder == null || !ClipLibrary.IsInside(t.Path!, d.Folder),
            Kind.Back => true,
            _ => false,
        };
    }

    private Target? TargetAt(Point p)
    {
        foreach (var t in _targets)
        {
            if (!t.Element.IsVisible || !Accepts(t)) continue;
            var r = Bounds(t);
            r.Inflate(6, 6);
            if (r.Contains(p)) return t;
        }
        return null;
    }

    /// <summary>The picture part of a tile (or the whole back button).</summary>
    private Rect Bounds(Target t)
    {
        var r = t.Element.TransformToAncestor(this).TransformBounds(new Rect(t.Element.RenderSize));
        if (t.Kind is Kind.Clip) r.Height = TileH;
        if (t.Kind is Kind.Folder or Kind.Favorites) r.Height = TileH;
        return r;
    }

    private void ShowRing(Target? t)
    {
        if (t == null)
        {
            Ui.Animate(_dropRing, OpacityProperty, 0, 140);
            Ui.Animate(_dropHint, OpacityProperty, 0, 140);
            return;
        }
        var r = Bounds(t);
        r.Inflate(4, 4);
        bool wasVisible = _dropRing.Opacity > 0.05;
        _dropRing.Width = r.Width;
        _dropRing.Height = r.Height;
        _dropRing.CornerRadius = new CornerRadius(t.Kind == Kind.Back ? 16 : 15);
        if (wasVisible)
        {
            Ui.Animate(_dropRing, Canvas.LeftProperty, r.X, 160);
            Ui.Animate(_dropRing, Canvas.TopProperty, r.Y, 160);
        }
        else { Canvas.SetLeft(_dropRing, r.X); Canvas.SetTop(_dropRing, r.Y); }
        Ui.Animate(_dropRing, OpacityProperty, 1, 140);

        _dropHintText.Text = t.Kind switch
        {
            Kind.Clip => "Créer un dossier",
            Kind.Favorites => "Ajouter aux favoris",
            Kind.Back => "Sortir du dossier",
            _ => "Ranger ici",
        };
        _dropHint.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(_dropHint, t.Kind == Kind.Back ? r.Right + 8 : r.X + (r.Width - _dropHint.DesiredSize.Width) / 2);
        Canvas.SetTop(_dropHint, t.Kind == Kind.Back ? r.Y + (r.Height - _dropHint.DesiredSize.Height) / 2 : r.Y + r.Height / 2 - _dropHint.DesiredSize.Height / 2);
        Ui.Animate(_dropHint, OpacityProperty, 1, 160);
        Ui.Pop(_dropHint, 0.85);
    }

    private void OnDragDrop(object sender, MouseButtonEventArgs e)
    {
        if (_drag == null || _dropping) return;
        e.Handled = true;
        var d = _drag;
        if (d.Over == null) { CancelDrag(); return; }

        _dropping = true;
        ReleaseMouseCapture();
        var target = d.Over;
        ShowRing(null);
        // the ghost dives into the target
        var r = Bounds(target);
        double tx = r.X + r.Width / 2 - d.Grab.X, ty = r.Y + r.Height / 2 - d.Grab.Y;
        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        Ui.Animate(d.Move, TranslateTransform.XProperty, tx, 260, ease);
        Ui.Animate(d.Move, TranslateTransform.YProperty, ty, 260, ease);
        Ui.Animate(d.Scale, ScaleTransform.ScaleXProperty, 0.1, 260, ease);
        Ui.Animate(d.Scale, ScaleTransform.ScaleYProperty, 0.1, 260, ease);
        Ui.Animate(d.Ghost, OpacityProperty, 0, 260, ease, done: () =>
        {
            _dragLayer.Children.Remove(d.Ghost);
            _drag = null;
            _dropping = false;
            Apply(d, target);
        });
    }

    private void Apply(DragState d, Target t)
    {
        string? newFolder = null;
        try
        {
            _selfChange = true;
            string? into = t.Kind switch
            {
                Kind.Folder => t.Path,
                Kind.Back => ParentView() ?? Root,
                _ => null,
            };
            if (t.Kind == Kind.Favorites && d.Clip != null)
            {
                if (!d.Clip.IsFavorite) ClipLibrary.SetFavorite(d.Clip, true);
                Ui.Animate(d.Card, OpacityProperty, 1, 200);
                Ui.Pop(t.Element, 1.08);
                return;
            }
            if (t.Kind == Kind.Clip && d.Clip != null && t.Clip != null)
                newFolder = ClipLibrary.GroupInNewFolder(Current, t.Clip, d.Clip);
            else if (into != null && d.Clip != null) ClipLibrary.MoveTo(d.Clip, into);
            else if (into != null && d.Folder != null) ClipLibrary.MoveFolder(d.Folder, into);
        }
        catch (Exception ex)
        {
            Log.Write("Move: " + ex.Message);
            (Window.GetWindow(this) as MainWindow)?.ShowToast("Impossible de déplacer cet élément", false);
        }
        finally { _selfChange = false; }

        if (t.Kind == Kind.Back) Ui.Pop(_back, 1.2);
        Reload();
        if (newFolder != null) RenameTile(newFolder);
        else if (t.Path != null && _cards.TryGetValue(t.Path, out var landed)) Ui.Pop(landed, 1.06);
    }

    private void CancelDrag()
    {
        var d = _drag;
        if (d == null) return;
        _dropping = true;
        if (IsMouseCaptured) ReleaseMouseCapture();
        ShowRing(null);
        // fly back to where it came from
        var home = d.Card.TransformToAncestor(this).Transform(new Point(0, 0));
        Ui.Animate(d.Move, TranslateTransform.XProperty, home.X, 280, Ui.Out);
        Ui.Animate(d.Move, TranslateTransform.YProperty, home.Y, 280, Ui.Out);
        Ui.Animate(d.Scale, ScaleTransform.ScaleXProperty, 1, 280, Ui.Out);
        Ui.Animate(d.Scale, ScaleTransform.ScaleYProperty, 1, 280, Ui.Out);
        Ui.Animate(d.Card, OpacityProperty, 1, 280, done: () =>
        {
            _dragLayer.Children.Remove(d.Ghost);
            _drag = null;
            _dropping = false;
        });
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
        _targets.RemoveAll(t => t.Element == card);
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
}
