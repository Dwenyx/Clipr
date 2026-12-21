using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;

namespace Clipr.UI;

/// <summary>Small confirmation window shown by "Apps &amp; features" → Uninstall.</summary>
public sealed class UninstallWindow : Window
{
    public UninstallWindow()
    {
        Title = Lang.T("Désinstaller Clipr");
        Width = 440; SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Ui.Brush("Bg");
        FontFamily = (FontFamily)Application.Current.Resources["UiFont"];
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 30, GlassFrameThickness = new Thickness(0), ResizeBorderThickness = new Thickness(0) });

        var sp = new StackPanel { Margin = new Thickness(34, 34, 34, 28) };
        var h = Ui.Text(Lang.T("Désinstaller Clipr ?"), "H1");
        h.FontSize = 24;
        sp.Children.Add(h);
        var t = Ui.Text(Lang.T("L'app, ses réglages et son moteur vidéo seront supprimés. Tes clips restent dans ton dossier Vidéos."), "Sub", 14);
        t.Margin = new Thickness(0, 10, 0, 0);
        sp.Children.Add(t);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 26, 0, 0) };
        var cancel = Ui.Button("Garder Clipr", "GhostButton", Close);
        var go = Ui.Button(Lang.T("Désinstaller"), "PrimaryButton", () =>
        {
            Installer.Uninstall();
            sp.Children.Clear();
            var done = Ui.Text(Lang.T("Clipr a été désinstallé. À bientôt !"), "Body", 15);
            sp.Children.Add(done);
            Ui.Enter(done);
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1.6) };
            timer.Tick += (_, _) => { timer.Stop(); Close(); };
            timer.Start();
        });
        go.Margin = new Thickness(10, 0, 0, 0);
        buttons.Children.Add(cancel);
        buttons.Children.Add(go);
        sp.Children.Add(buttons);
        Content = sp;
        Ui.Enter(sp);
    }
}
