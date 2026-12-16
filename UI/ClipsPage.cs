using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Clipr.UI;

/// <summary>A clip tile: preview, duration badge, hover zoom, open on click.</summary>
public static class ClipCard
{
    public static Border Build(ClipItem item, bool small, Action<ClipItem, Border>? onDelete)
    {
        double w = small ? 170 : 240, h = small ? 96 : 135;

        var img = new Image { Stretch = Stretch.UniformToFill };
        img.SetBinding(Image.SourceProperty, new Binding(nameof(ClipItem.Thumb)) { Source = item });
        var imgScale = new ScaleTransform(1, 1);
        img.RenderTransformOrigin = new Point(0.5, 0.5);
        img.RenderTransform = imgScale;

        var thumb = new Grid { Width = w, Height = h, ClipToBounds = true, Background = Ui.Brush("Surface2") };
        thumb.Children.Add(Ui.Icon("M9,7 L17,12 L9,17 Z", 22, Ui.Brush("Surface3"), 2));
        thumb.Children.Add(img);

        // play overlay
        var play = new Border
        {
            Width = 44, Height = 44, CornerRadius = new CornerRadius(22), Opacity = 0,
            Background = new SolidColorBrush(Color.FromArgb(170, 14, 14, 18)),
            Child = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M0,0 L11,7 L0,14 Z"), Fill = Brushes.White, Margin = new Thickness(4, 0, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        };
        thumb.Children.Add(play);

        var badge = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(190, 0, 0, 0)), CornerRadius = new CornerRadius(6),
            Padding = new Thickness(6, 2, 6, 2), Margin = new Thickness(8),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
        };
        var badgeText = new TextBlock { Foreground = Brushes.White, FontSize = 11.5, FontWeight = FontWeights.SemiBold };
        badgeText.SetBinding(TextBlock.TextProperty, new Binding(nameof(ClipItem.Duration)) { Source = item });
        badge.Child = badgeText;
        badge.SetBinding(UIElement.VisibilityProperty, new Binding(nameof(ClipItem.Duration))
        {
            Source = item,
            Converter = new FuncConverter(v => string.IsNullOrEmpty(v as string) ? Visibility.Collapsed : Visibility.Visible),
        });
        thumb.Children.Add(badge);
        if (item.IsRecording)
        {
            var tag = new Border
            {
                Background = Ui.Brush("Rec"), CornerRadius = new CornerRadius(6), Padding = new Thickness(6, 2, 6, 2), Margin = new Thickness(8),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
                Child = new TextBlock { Text = "REC", Foreground = Brushes.White, FontSize = 10.5, FontWeight = FontWeights.Bold },
            };
            thumb.Children.Add(tag);
        }

        // action buttons (large tiles only)
        StackPanel? actions = null;
        if (!small)
        {
            actions = new StackPanel
            {
                Orientation = Orientation.Horizontal, Opacity = 0, Margin = new Thickness(8),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            };
            actions.Children.Add(MiniButton("M3,7 L9,7 L11,9 L21,9 L21,19 L3,19 Z", "Afficher dans le dossier",
                () => Process.Start("explorer.exe", $"/select,\"{item.Path}\"")));
            thumb.Children.Add(actions);
        }

        var thumbBorder = new Border { CornerRadius = new CornerRadius(12), Child = thumb, ClipToBounds = true };
        thumb.Clip = new RectangleGeometry(new Rect(0, 0, w, h), 12, 12);

        var info = new DockPanel { Margin = new Thickness(4, 9, 4, 0) };
        if (!small)
        {
            var size = Ui.Text(item.SizeText, "Sub", 12);
            DockPanel.SetDock(size, Dock.Right);
            info.Children.Add(size);
        }
        var title = Ui.Text(item.Title, "Body", small ? 12.5 : 13.5);
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        title.TextWrapping = TextWrapping.NoWrap;
        info.Children.Add(title);

        var stack = new StackPanel();
        stack.Children.Add(thumbBorder);
        stack.Children.Add(info);

        var card = new Border { Child = stack, Width = w, Cursor = Cursors.Hand, Background = Brushes.Transparent };
        var lift = new TranslateTransform();
        thumbBorder.RenderTransform = lift;

        if (onDelete != null && actions != null)
            actions.Children.Add(MiniButton("M5,7 L19,7 M10,7 L10,4.5 L14,4.5 L14,7 M7,7 L8,20 L16,20 L17,7", "Supprimer (corbeille)",
                () => onDelete(item, card)));

        card.MouseEnter += (_, _) =>
        {
            Ui.Animate(imgScale, ScaleTransform.ScaleXProperty, 1.07, 380);
            Ui.Animate(imgScale, ScaleTransform.ScaleYProperty, 1.07, 380);
            Ui.Animate(lift, TranslateTransform.YProperty, -3, 250);
            Ui.Animate(play, UIElement.OpacityProperty, 1, 200);
            if (actions != null) Ui.Animate(actions, UIElement.OpacityProperty, 1, 200);
        };
        card.MouseLeave += (_, _) =>
        {
            Ui.Animate(imgScale, ScaleTransform.ScaleXProperty, 1, 380);
            Ui.Animate(imgScale, ScaleTransform.ScaleYProperty, 1, 380);
            Ui.Animate(lift, TranslateTransform.YProperty, 0, 250);
            Ui.Animate(play, UIElement.OpacityProperty, 0, 200);
            if (actions != null) Ui.Animate(actions, UIElement.OpacityProperty, 0, 200);
        };
        card.MouseLeftButtonUp += (_, e) =>
        {
            if (e.Handled) return;
            Sounds.Play(Sfx.Click);
            if (Window.GetWindow(card) is MainWindow mw) { mw.OpenPreview(item); return; }
            try { Process.Start(new ProcessStartInfo(item.Path) { UseShellExecute = true }); }
            catch (Exception ex) { Log.Write("Open clip: " + ex.Message); }
        };
        return card;
    }

    private static Border MiniButton(string icon, string tip, Action action)
    {
        var b = new Border
        {
            Width = 30, Height = 30, CornerRadius = new CornerRadius(8), Margin = new Thickness(6, 0, 0, 0),
            Background = new SolidColorBrush(Color.FromArgb(190, 14, 14, 18)), ToolTip = tip, Cursor = Cursors.Hand,
            Child = Ui.Icon(icon, 15, Brushes.White, 1.7),
        };
        b.MouseEnter += (_, _) => b.Background = new SolidColorBrush(Color.FromArgb(235, 40, 40, 50));
        b.MouseLeave += (_, _) => b.Background = new SolidColorBrush(Color.FromArgb(190, 14, 14, 18));
        b.MouseLeftButtonUp += (_, e) => { e.Handled = true; Sounds.Play(Sfx.Click); action(); };
        return b;
    }
}

public sealed class FuncConverter : IValueConverter
{
    private readonly Func<object?, object> _f;
    public FuncConverter(Func<object?, object> f) => _f = f;
    public object Convert(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) => _f(value);
    public object ConvertBack(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Gallery of all clips.</summary>
public sealed class ClipsPage : UserControl
{
    private readonly ClipService _svc;
    private readonly WrapPanel _grid = new();
    private readonly TextBlock _count = Ui.Text("", "Sub", 14);
    private readonly StackPanel _empty = new() { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 80, 0, 0), Visibility = Visibility.Collapsed };

    public ClipsPage(ClipService svc)
    {
        _svc = svc;
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 22) };
        var folder = Ui.Button("Ouvrir le dossier", "GhostButton", OpenFolder, "M3,7 L9,7 L11,9 L21,9 L21,19 L3,19 Z");
        folder.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(folder, Dock.Right);
        header.Children.Add(folder);
        var titles = new StackPanel();
        titles.Children.Add(Ui.Text("Mes clips", "H1"));
        _count.Margin = new Thickness(0, 4, 0, 0);
        titles.Children.Add(_count);
        header.Children.Add(titles);

        var bigIcon = Ui.Icon("M4,5 L20,5 L20,19 L4,19 Z M10,9 L15,12 L10,15 Z", 46, Ui.Brush("Surface3"), 1.6);
        _empty.Children.Add(bigIcon);
        var e1 = Ui.Text("Aucun clip pour l'instant", "Body", 17);
        e1.HorizontalAlignment = HorizontalAlignment.Center;
        e1.Margin = new Thickness(0, 16, 0, 4);
        e1.FontWeight = FontWeights.SemiBold;
        _empty.Children.Add(e1);
        var e2 = Ui.Text($"Lance un jeu et appuie sur {Ui.HotkeyText(svc.Settings)}, ou {Ui.RecordHotkeyText(svc.Settings)} pour un enregistrement libre.", "Sub");
        e2.HorizontalAlignment = HorizontalAlignment.Center;
        _empty.Children.Add(e2);

        var body = new Grid();
        body.Children.Add(_grid);
        body.Children.Add(_empty);
        var dock = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        dock.Children.Add(header);
        dock.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Margin = new Thickness(0, 0, -16, 0), Padding = new Thickness(0, 0, 16, 0) });
        Content = dock;

        Ui.Enter(titles, 0);
        // rebuilding every tile on each visit made page changes stutter: only reload when something changed
        Loaded += (_, _) => { if (_dirty) Reload(); };
        _svc.ClipSaved += OnSaved;
        _svc.SettingsChanged += OnSettings;
        ClipLibrary.Deleted += OnDeleted;
        _folder = svc.Settings.OutputFolder;
    }

    private bool _dirty = true;
    private string _folder;
    private readonly Dictionary<string, Border> _cards = new(StringComparer.OrdinalIgnoreCase);

    public void Detach()
    {
        _svc.ClipSaved -= OnSaved;
        _svc.SettingsChanged -= OnSettings;
        ClipLibrary.Deleted -= OnDeleted;
    }

    private void OnSaved(string _, bool __) { _dirty = true; if (IsLoaded) Reload(); }

    private void OnSettings()
    {
        if (string.Equals(_folder, _svc.Settings.OutputFolder, StringComparison.OrdinalIgnoreCase)) return;
        _folder = _svc.Settings.OutputFolder;
        _dirty = true;
        if (IsLoaded) Reload();
    }

    private void Reload()
    {
        _dirty = false;
        var clips = ClipLibrary.List(_svc.Settings.OutputFolder);
        _grid.Children.Clear();
        _cards.Clear();
        UpdateCount(clips.Count);
        int i = 0;
        foreach (var c in clips)
        {
            var card = ClipCard.Build(c, small: false, onDelete: Delete);
            card.Margin = new Thickness(0, 0, 18, 22);
            _cards[c.Path] = card;
            _grid.Children.Add(card);
            Ui.Enter(card, Math.Min(i++, 16) * 35, 18, 380);
            _ = ClipLibrary.LoadAsync(c, _svc.FfmpegPath);
        }
    }

    private void UpdateCount(int n)
    {
        _count.Text = n switch { 0 => "Rien pour le moment", 1 => "1 clip", _ => $"{n} clips" };
        _empty.Visibility = n == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (n == 0) Ui.Enter(_empty);
    }

    private void Delete(ClipItem item, Border card)
    {
        try { ClipLibrary.Delete(item); }
        catch (Exception ex) { Log.Write("Delete: " + ex.Message); }
    }

    /// <summary>A clip was deleted (here or from the preview): shrink its tile away.</summary>
    private void OnDeleted(string path)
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
            UpdateCount(_grid.Children.Count);
        });
    }

    private void OpenFolder()
    {
        Directory.CreateDirectory(_svc.Settings.OutputFolder);
        Process.Start("explorer.exe", $"\"{_svc.Settings.OutputFolder}\"");
    }
}
