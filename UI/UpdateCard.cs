using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Clipr.UI;

/// <summary>Sidebar card: "Nouvelle version" → one click downloads, installs and relaunches.</summary>
public sealed class UpdateCard : Border
{
    private readonly Updater.Release _release;
    private readonly ClipService _svc;
    private readonly TextBlock _sub;
    private readonly Button _button;
    private readonly Border _bar;
    private readonly Grid _track;
    private bool _busy;

    public UpdateCard(Updater.Release release, ClipService svc)
    {
        _release = release;
        _svc = svc;
        CornerRadius = new CornerRadius(14);
        Background = Ui.Brush("AccentSoft");
        BorderBrush = Ui.Brush("Accent");
        BorderThickness = new Thickness(1);
        Padding = new Thickness(14, 12, 14, 12);
        Margin = new Thickness(0, 0, 0, 10);

        var sp = new StackPanel();
        var title = Ui.Text($"Version {release.Version} disponible", "Body", 13.5);
        title.FontWeight = FontWeights.SemiBold;
        sp.Children.Add(title);
        _sub = Ui.Text(Lang.T("Installe-la en un clic, Clipr redémarre tout seul."), "Sub", 12);
        _sub.Margin = new Thickness(0, 3, 0, 10);
        sp.Children.Add(_sub);

        _track = new Grid { Height = 4, Margin = new Thickness(0, 0, 0, 10), Visibility = Visibility.Collapsed };
        _track.Children.Add(new Border { CornerRadius = new CornerRadius(2), Background = Ui.Brush("Surface3") });
        _bar = new Border { CornerRadius = new CornerRadius(2), Background = Ui.Brush("Accent"), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
        _track.Children.Add(_bar);
        sp.Children.Add(_track);

        _button = Ui.Button(Lang.T("Mettre à jour"), "PrimaryButton", Start);
        _button.Padding = new Thickness(14, 7, 14, 7);
        _button.HorizontalAlignment = HorizontalAlignment.Stretch;
        sp.Children.Add(_button);
        if (!string.IsNullOrWhiteSpace(release.Notes)) ToolTip = release.Notes;
        Child = sp;
        Ui.Enter(this, 0, 16, 420);
    }

    private async void Start()
    {
        if (_busy) return;
        if (_svc.IsRecording || _svc.IsFinishingRecording)
        {
            _sub.Text = Lang.T("Termine ton enregistrement avant de mettre à jour.");
            Ui.Pop(_sub, 1.05);
            return;
        }
        _busy = true;
        _button.IsEnabled = false;
        _track.Visibility = Visibility.Visible;
        _sub.Text = Lang.T("Téléchargement…");
        try
        {
            var progress = new Progress<double>(p =>
            {
                double w = Math.Max(0, _track.ActualWidth * p);
                Ui.Animate(_bar, WidthProperty, w, 150);
                _sub.Text = Lang.F("Téléchargement… {0:P0}", p);
            });
            var path = await Updater.DownloadAsync(_release, progress, CancellationToken.None);
            _sub.Text = Lang.T("Installation…");
            Sounds.Play(Sfx.Done);
            await Task.Delay(500);
            Updater.Launch(path);
            ((App)Application.Current).QuitForUpdate();
        }
        catch (Exception ex)
        {
            Log.Write("Update failed: " + ex);
            Sounds.Play(Sfx.Error);
            _sub.Text = Lang.T("Échec du téléchargement. Réessaie.");
            _button.IsEnabled = true;
            _busy = false;
        }
    }
}
