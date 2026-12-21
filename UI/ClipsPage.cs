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
        thumb.Children.Add(Ui.Icon(item.IsImage ? ShotIcon : "M9,7 L17,12 L9,17 Z", 22, Ui.Brush("Surface3"), 2));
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
        if (item.IsImage) play.Child = Ui.Icon("M4,9 L4,4 L9,4 M15,4 L20,4 L20,9 M20,15 L20,20 L15,20 M9,20 L4,20 L4,15", 16, Brushes.White, 1.8);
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

        // gold star when the clip is a favorite
        var favBadge = new Border
        {
            Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Margin = new Thickness(8),
            Background = new SolidColorBrush(Color.FromArgb(190, 0, 0, 0)),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Child = new System.Windows.Shapes.Path { Data = Geometry.Parse(ClipPreview.StarIcon), Fill = ClipPreview.Gold, Stretch = Stretch.Uniform, Width = 13, Height = 13 },
        };
        favBadge.SetBinding(UIElement.VisibilityProperty, new Binding(nameof(ClipItem.IsFavorite))
        {
            Source = item,
            Converter = new FuncConverter(v => v is true ? Visibility.Visible : Visibility.Collapsed),
        });
        thumb.Children.Add(favBadge);
        if (item.IsRecording || item.IsImage)
        {
            var tag = new Border
            {
                Background = item.IsImage ? new SolidColorBrush(Color.FromArgb(190, 0, 0, 0)) : Ui.Brush("Rec"), CornerRadius = new CornerRadius(6), Padding = new Thickness(6, 2, 6, 2), Margin = new Thickness(8),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
                Child = new TextBlock { Text = item.IsImage ? "IMAGE" : "REC", Foreground = Brushes.White, FontSize = 10.5, FontWeight = FontWeights.Bold },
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
            actions.Children.Add(MiniButton(ClipPreview.StarIcon, "Favori",
                () => { ClipLibrary.SetFavorite(item, !item.IsFavorite); Ui.Pop(favBadge, 1.4); }));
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
            actions.Children.Add(MiniButton("M5,7 L19,7 M10,7 L10,4.5 L14,4.5 L14,7 M7,7 L8,20 L16,20 L17,7", Lang.T("Supprimer (corbeille)"),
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
           
            if (Window.GetWindow(card) is MainWindow mw) { mw.OpenPreview(item); return; }
            try { Process.Start(new ProcessStartInfo(item.Path) { UseShellExecute = true }); }
            catch (Exception ex) { Log.Write("Open clip: " + ex.Message); }
        };
        return card;
    }

    /// <summary>Screenshot icon: a camera.</summary>
    public const string ShotIcon = "M4,8 L8,8 L9.5,5.5 L14.5,5.5 L16,8 L20,8 L20,19 L4,19 Z M12,10 A3.2,3.2 0 1 1 11.99,10 Z";

    private static Border MiniButton(string icon, string tip, Action action)
    {
        var b = new Border
        {
            Width = 30, Height = 30, CornerRadius = new CornerRadius(8), Margin = new Thickness(6, 0, 0, 0),
            Background = new SolidColorBrush(Color.FromArgb(190, 14, 14, 18)), ToolTip = tip, Cursor = Cursors.Hand, Tag = "nodrag",
            Child = Ui.Icon(icon, 15, Brushes.White, 1.7),
        };
        b.MouseEnter += (_, _) => b.Background = new SolidColorBrush(Color.FromArgb(235, 40, 40, 50));
        b.MouseLeave += (_, _) => b.Background = new SolidColorBrush(Color.FromArgb(190, 14, 14, 18));
        b.MouseLeftButtonUp += (_, e) => { e.Handled = true; action(); };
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

