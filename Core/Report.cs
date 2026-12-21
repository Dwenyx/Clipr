using System.IO.Compression;
using System.Text;

namespace Clipr;

/// <summary>
/// "Signaler un problème": a zip with the journal, the settings and what the PC has (screens, graphics
/// chips, encoder), put on the desktop, plus the GitHub page to send it. Nothing leaves the PC by itself.
/// </summary>
public static class Report
{
    public const string IssuesUrl = "https://github.com/Dwenyx/Clipr/issues/new";
    private static string CrashMark => Path.Combine(Log.Dir, "crashed.txt");

    /// <summary>Called by the crash handler: next launch offers to send a report.</summary>
    public static void MarkCrash(string what)
    {
        try { File.WriteAllText(CrashMark, DateTime.Now.ToString("u") + "\n" + what); } catch { }
    }

    /// <summary>True once after a crash (the mark is removed).</summary>
    public static bool TakeCrashMark()
    {
        try
        {
            if (!File.Exists(CrashMark)) return false;
            File.Delete(CrashMark);
            return true;
        }
        catch { return false; }
    }

    public static string SystemInfo(Settings s)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Clipr {Updater.Current}");
        sb.AppendLine($"Windows : {Environment.OSVersion.VersionString} ({(Environment.Is64BitOperatingSystem ? "64" : "32")} bits)");
        sb.AppendLine($"Processeur : {Environment.ProcessorCount} cœurs");
        sb.AppendLine($"Encodeur : {s.Encoder} / capture {s.CaptureApi}");
        sb.AppendLine($"Réglages : {s.Fps} im/s, {s.Quality}, clip {s.ClipSeconds} s, écran {s.MonitorIndex}, son PC {s.RecordSystemAudio}, micro {s.RecordMic}");
        foreach (var o in Displays.List())
            sb.AppendLine($"Écran {o.DeviceName.TrimEnd('\0')} {o.Width}x{o.Height} sur « {o.AdapterName.TrimEnd('\0')} » (carte {o.Adapter}, sortie {o.Index})");
        try
        {
            var p = System.Windows.Forms.SystemInformation.PowerStatus;
            sb.AppendLine($"Batterie : {(p.BatteryChargeStatus.HasFlag(System.Windows.Forms.BatteryChargeStatus.NoSystemBattery) ? "aucune (PC fixe)" : $"{p.BatteryLifePercent:P0}, secteur {p.PowerLineStatus}")}");
        }
        catch { }
        return sb.ToString();
    }

    /// <summary>Builds the zip on the desktop and opens it in Explorer with the GitHub page. Returns its path.</summary>
    public static string Create(Settings s)
    {
        string desk = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        string zip = Path.Combine(desk, $"Clipr-rapport-{DateTime.Now:yyyy-MM-dd-HHmm}.zip");
        if (File.Exists(zip)) File.Delete(zip);
        string info = SystemInfo(s);
        using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            void Add(string name, string text)
            {
                using var w = new StreamWriter(z.CreateEntry(name).Open(), new UTF8Encoding(false));
                w.Write(text);
            }
            Add("systeme.txt", info);
            string log = Path.Combine(Log.Dir, "log.txt");
            if (File.Exists(log))
            {
                // the last 1 MB is plenty and keeps the zip small
                using var fs = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (fs.Length > 1 << 20) fs.Seek(-(1 << 20), SeekOrigin.End);
                using var r = new StreamReader(fs);
                Add("log.txt", r.ReadToEnd());
            }
            string settings = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Clipr", "settings.json");
            if (File.Exists(settings)) Add("settings.json", File.ReadAllText(settings));
        }
        try { Process.Start("explorer.exe", $"/select,\"{zip}\""); } catch { }
        string body = Lang.T("Explique en une phrase ce qui s'est passé :\n\n\n") +
                      Lang.T("Glisse ici le fichier ") + Path.GetFileName(zip) + Lang.T(" (il est sur ton bureau).\n\n```\n") + info + "```";
        string url = IssuesUrl + "?title=" + Uri.EscapeDataString(Lang.T("Problème avec Clipr ") + Updater.Current) + "&body=" + Uri.EscapeDataString(body);
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
        Log.Write("Rapport créé : " + zip);
        return zip;
    }
}
