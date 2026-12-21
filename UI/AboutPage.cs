using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Clipr.UI;

public sealed class AboutPage : UserControl
{
    public AboutPage(ClipService svc)
    {
        var root = new StackPanel();
        root.Children.Add(Ui.Text(Lang.T("À propos"), "H1"));

        var logo = Ui.Logo(64, animate: true);
        var head = new StackPanel { Orientation = Orientation.Horizontal };
        head.Children.Add(logo);
        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(18, 0, 0, 0) };
        var name = Ui.Text("Clipr", "Body", 22);
        name.FontWeight = FontWeights.SemiBold;
        names.Children.Add(name);
        names.Children.Add(Ui.Text(Lang.T("Version ") + Installer.Version, "Sub"));
        head.Children.Add(names);

        var card = new StackPanel();
        card.Children.Add(head);
        var p = Ui.Text(Lang.T("Clipr garde en mémoire les dernières secondes de ton écran et les sauve d'une touche. ") +
                        Lang.T("La capture et l'encodage passent par ta carte graphique : ton processeur reste libre pour tes jeux."), "Sub", 14);
        p.Margin = new Thickness(0, 18, 0, 0);
        p.MaxWidth = 560;
        p.HorizontalAlignment = HorizontalAlignment.Left;
        card.Children.Add(p);

        var credits = Ui.Text(Lang.T("Sons : Pixabay (pixabay.com), licence Pixabay Content License ; erreur et fin d'installation : Kenney (kenney.nl), CC0. ") +
                              Lang.T("Capture et encodage : FFmpeg (GPLv3, programme séparé). Audio : NAudio (MIT).\n© 2026 Dwenyx. Tous droits réservés."), "Sub", 12.5);
        credits.Margin = new Thickness(0, 14, 0, 0);
        card.Children.Add(credits);
        var c = Ui.Card(card, new Thickness(26));
        c.Margin = new Thickness(0, 24, 0, 0);
        root.Children.Add(c);

        var tools = new WrapPanel { Margin = new Thickness(0, 18, 0, 0) };
        var log = Ui.Button(Lang.T("Ouvrir le journal"), "GhostButton", () =>
        {
            var f = System.IO.Path.Combine(Log.Dir, "log.txt");
            if (File.Exists(f)) Process.Start(new ProcessStartInfo(f) { UseShellExecute = true });
        });
        var uninstall = Ui.Button(Lang.T("Désinstaller Clipr"), "GhostButton", () =>
        {
            if (Installer.IsRunningInstalled)
                Process.Start(new ProcessStartInfo(Installer.CurrentExe, "--uninstall") { UseShellExecute = false });
        });
        uninstall.Margin = new Thickness(10, 0, 0, 0);
        uninstall.Visibility = Installer.IsRunningInstalled ? Visibility.Visible : Visibility.Collapsed;
        TextBlock? updateLabel = null;
        var check = Ui.Button(Lang.T("Rechercher une mise à jour"), "GhostButton", async () =>
        {
            updateLabel!.Text = Lang.T("Recherche…");
            bool found = await ((App)Application.Current).CheckForUpdateAsync(silent: false, delayMs: 0);
            updateLabel.Text = found ? Lang.T("Mise à jour trouvée (à gauche)") : Lang.T("Tu as la dernière version");
        });
        updateLabel = (TextBlock)((StackPanel)check.Content).Children[^1];
        check.Margin = new Thickness(0, 0, 10, 0);
        tools.Children.Add(check);
        var report = Ui.Button(Lang.T("Signaler un problème"), "GhostButton", () =>
        {
            try { Report.Create(svc.Settings); }
            catch (Exception ex) { Log.Write("Report: " + ex.Message); }
        });
        report.Margin = new Thickness(0, 0, 10, 0);
        report.ToolTip = Lang.T("Crée un petit zip (journal + infos du PC) sur ton bureau et ouvre la page pour l'envoyer.");
        tools.Children.Add(report);
        tools.Children.Add(log);
        tools.Children.Add(uninstall);
        root.Children.Add(tools);

        Content = root;
        Ui.Enter(c, 0);
        Ui.Enter(tools, 80);
    }
}
