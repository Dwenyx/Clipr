using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace Clipr.UI;

/// <summary>Small card that slides in at the bottom-right of the screen, never steals focus from the game.</summary>
public sealed class ToastWindow : Window
{
    private static ToastWindow? _current;
    private readonly TranslateTransform _move = new(40, 0);

    private ToastWindow(string title, string subtitle, bool success, Action? onClick, bool rec)
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        ShowActivated = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        FontFamily = (FontFamily)Application.Current.Resources["UiFont"];

        var badge = new Grid { Width = 34, Height = 34 };
        badge.Children.Add(new Ellipse { Fill = rec ? Ui.Brush("Rec") : success ? Ui.Brush("Green") : Ui.Brush("Accent") });
        if (rec)
            badge.Children.Add(new Ellipse { Width = 12, Height = 12, Fill = Brushes.White });
        else
            badge.Children.Add(Ui.Icon(success ? "M6,12.5 L10,16.5 L18,8" : "M12,7 L12,13 M12,16.5 L12,16.6", 18, Ui.Brush("Bg"), 2.6));

        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 6, 0) };
        var t = Ui.Text(title, "Body", 14.5);
        t.FontWeight = FontWeights.SemiBold;
        texts.Children.Add(t);
        if (!string.IsNullOrEmpty(subtitle))
        {
            var s = Ui.Text(subtitle, "Sub", 12.5);
            s.MaxWidth = 260;
            texts.Children.Add(s);
        }

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(badge);
        row.Children.Add(texts);

        var card = new Border
        {
            Background = Ui.Brush("Surface2"), CornerRadius = new CornerRadius(16), Padding = new Thickness(14, 12, 18, 12),
            Margin = new Thickness(18), BorderBrush = Ui.Brush("Surface3"), BorderThickness = new Thickness(1),
            Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 4, Opacity = 0.5 },
            Child = row, RenderTransform = _move, Cursor = onClick != null ? System.Windows.Input.Cursors.Hand : null,
        };
        if (onClick != null) card.MouseLeftButtonUp += (_, _) => { onClick(); Dismiss(); };
        Content = card;
        Opacity = 0;

        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            int ex = GetWindowLong(h, -20);
            SetWindowLong(h, -20, ex | 0x08000000 /*NOACTIVATE*/ | 0x00000080 /*TOOLWINDOW*/);
        };
        Loaded += (_, _) =>
        {
            var wa = SystemParameters.WorkArea;
            Left = wa.Right - ActualWidth - 4;
            Top = wa.Bottom - ActualHeight - 4;
            Ui.Animate(this, OpacityProperty, 1, 220);
            Ui.Animate(_move, TranslateTransform.XProperty, 0, 420, Ui.Back);
            Ui.Pop(badge, 1.3);
        };
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3.2) };
        timer.Tick += (_, _) => { timer.Stop(); Dismiss(); };
        timer.Start();
    }

    private bool _closing;
    private void Dismiss()
    {
        if (_closing) return;
        _closing = true;
        Ui.Animate(_move, TranslateTransform.XProperty, 40, 260);
        Ui.Animate(this, OpacityProperty, 0, 260, done: () => { Close(); if (_current == this) _current = null; });
    }

    public static void Show(string title, string subtitle, bool success = true, Action? onClick = null, bool rec = false)
    {
        _current?.Close();
        _current = new ToastWindow(title, subtitle, success, onClick, rec);
        _current.Show();
    }

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr h, int i, int v);
}
