using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Clipr.UI;

/// <summary>In-app "are you sure?" card over a dimmed page. Esc = cancel, Enter = confirm.</summary>
public sealed class ConfirmDialog : Grid
{
    private readonly Action _onYes;
    private readonly Border _card;
    private readonly ScaleTransform _scale = new(0.92, 0.92);
    private bool _closing;

    public event Action? Closed;

    public ConfirmDialog(string title, string message, string confirmText, Action onYes)
    {
        _onYes = onYes;
        Focusable = true;
        FocusVisualStyle = null;
        Background = new SolidColorBrush(Color.FromArgb(150, 0, 0, 0));
        Opacity = 0;
        MouseLeftButtonUp += (_, e) => { if (e.OriginalSource == this) Close(false); };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { e.Handled = true; Close(false); }
            else if (e.Key == Key.Enter) { e.Handled = true; Close(true); }
        };

        var icon = new Border
        {
            Width = 46, Height = 46, CornerRadius = new CornerRadius(23), HorizontalAlignment = HorizontalAlignment.Left,
            Background = new SolidColorBrush(Color.FromArgb(40, 0xFF, 0x3B, 0x4E)),
            Child = Ui.Icon("M5,7 L19,7 M10,7 L10,4.5 L14,4.5 L14,7 M7,7 L8,20 L16,20 L17,7", 20, Ui.Brush("Rec"), 1.9),
        };
        var t = Ui.Text(title, "H2", 18);
        t.Margin = new Thickness(0, 16, 0, 6);
        var m = Ui.Text(message, "Sub", 13.5);
        m.TextWrapping = TextWrapping.Wrap;

        var cancel = Ui.Button(Lang.T("Annuler"), "GhostButton", () => Close(false));
        var yes = Ui.Button(confirmText, "PrimaryButton", () => Close(true));
        yes.Foreground = Brushes.White;
        yes.Loaded += (_, _) => { if (yes.Template.FindName("Bd", yes) is Border bd) bd.Background = Ui.Brush("Rec"); };
        yes.Margin = new Thickness(10, 0, 0, 0);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 22, 0, 0) };
        buttons.Children.Add(cancel);
        buttons.Children.Add(yes);

        var sp = new StackPanel();
        sp.Children.Add(icon);
        sp.Children.Add(t);
        sp.Children.Add(m);
        sp.Children.Add(buttons);

        _card = new Border
        {
            Width = 380, Padding = new Thickness(24, 22, 24, 20), CornerRadius = new CornerRadius(18),
            Background = Ui.Brush("Surface"), BorderBrush = new SolidColorBrush(Color.FromArgb(28, 255, 255, 255)), BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = _scale, Child = sp,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 40, ShadowDepth = 10, Opacity = 0.55, Color = Colors.Black },
        };
        Children.Add(_card);

        Loaded += (_, _) =>
        {
            Focus();
            Ui.Animate(this, OpacityProperty, 1, 180, Ui.Out);
            Ui.Animate(_scale, ScaleTransform.ScaleXProperty, 1, 320, Ui.Back);
            Ui.Animate(_scale, ScaleTransform.ScaleYProperty, 1, 320, Ui.Back);
        };
    }

    private void Close(bool confirmed)
    {
        if (_closing) return;
        _closing = true;
        IsHitTestVisible = false;
        Ui.Animate(_scale, ScaleTransform.ScaleXProperty, 0.95, 160, Ui.Out);
        Ui.Animate(_scale, ScaleTransform.ScaleYProperty, 0.95, 160, Ui.Out);
        Ui.Animate(this, OpacityProperty, 0, 160, Ui.Out, 0, null, () => Closed?.Invoke());
        if (confirmed)
        {
            try { _onYes(); } catch (Exception ex) { Log.Write("Confirm action: " + ex.Message); }
        }
    }
}
