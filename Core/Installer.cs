using Microsoft.Win32;

namespace Clipr;

/// <summary>
/// Clipr.exe is its own installer: launched from anywhere else than its install folder,
/// it copies itself to %LOCALAPPDATA%\Programs\Clipr (no admin rights), fetches ffmpeg,
/// creates shortcuts and registers itself in "Apps &amp; features".
/// </summary>
public static class Installer
{
    private const string AppKey = @"Software\Clipr";
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Clipr";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static string Version =>
        typeof(Installer).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "0";

    public static string DefaultDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Clipr");

    public static string? InstalledDir
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(AppKey);
            return k?.GetValue("InstallDir") as string;
        }
    }

    public static string CurrentExe => Environment.ProcessPath!;

    public static bool IsRunningInstalled
    {
        get
        {
            var dir = InstalledDir;
            if (dir == null) return false;
            return string.Equals(Path.GetFullPath(Path.GetDirectoryName(CurrentExe)!).TrimEnd('\\'),
                                 Path.GetFullPath(dir).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        }
    }

    public static string StartMenuShortcut => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Clipr.lnk");
    public static string DesktopShortcut => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Clipr.lnk");

    public sealed record Options(string Dir, bool DesktopShortcut, bool StartWithWindows);

    /// <summary>Always install into a dedicated "Clipr" folder, whatever folder the user picks.</summary>
    public static string NormalizeDir(string picked) =>
        string.Equals(Path.GetFileName(picked.TrimEnd('\\')), "Clipr", StringComparison.OrdinalIgnoreCase)
            ? picked.TrimEnd('\\')
            : Path.Combine(picked, "Clipr");

    public enum Step { Copy, Download, Detect, Finish }

    /// <summary>True in Clipr-Setup.exe: the app and ffmpeg travel inside it.</summary>
    public static bool HasPayload => typeof(Installer).Assembly.GetManifestResourceInfo("Payload.Clipr.exe.br") != null;

    private static async Task ExtractPayload(string name, string target, Action<double> progress, long expected, CancellationToken ct)
    {
        await using var res = typeof(Installer).Assembly.GetManifestResourceStream("Payload." + name + ".br")
            ?? throw new InvalidDataException("Fichier d'installation incomplet.");
        await using var brotli = new System.IO.Compression.BrotliStream(res, System.IO.Compression.CompressionMode.Decompress);
        await using (var dst = new FileStream(target + ".new", FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
        {
            var buf = new byte[1 << 20];
            long done = 0;
            int read;
            while ((read = await brotli.ReadAsync(buf, ct)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, read), ct);
                done += read;
                progress(Math.Min(0.99, (double)done / expected));
            }
        }
        File.Move(target + ".new", target, overwrite: true);
    }

    /// <summary>Runs the whole install. progress: (step, fraction of that step 0..1, detail text).</summary>
    public static async Task<string> InstallAsync(Options o, IProgress<(Step step, double frac, string detail)> progress, CancellationToken ct)
    {
        // 1. Copy the exe
        progress.Report((Step.Copy, 0, Lang.T("Fermeture des anciennes versions…")));
        o = o with { Dir = NormalizeDir(o.Dir) };
        await Task.Run(() => CloseRunningInstances(o.Dir), ct);
        Directory.CreateDirectory(o.Dir);
        string target = Path.Combine(o.Dir, "Clipr.exe");
        if (HasPayload)
        {
            await ExtractPayload("Clipr.exe", target, f => progress.Report((Step.Copy, f, Lang.T("Installation de l'application…"))), 150_000_000, ct);
        }
        else if (!string.Equals(Path.GetFullPath(CurrentExe), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
        {
            await using var src = new FileStream(CurrentExe, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            await using var dst = new FileStream(target + ".new", FileMode.Create, FileAccess.Write);
            var buf = new byte[1 << 20];
            long done = 0, total = src.Length;
            int read;
            while ((read = await src.ReadAsync(buf, ct)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, read), ct);
                done += read;
                progress.Report((Step.Copy, (double)done / total, Lang.T("Copie de Clipr…")));
            }
            dst.Close();
            File.Move(target + ".new", target, overwrite: true);
        }
        progress.Report((Step.Copy, 1, Lang.T("Clipr est copié")));

        // 2. ffmpeg: bundled in the setup, downloaded only as a fallback
        string? ffmpeg = null;
        if (HasPayload)
        {
            ffmpeg = Path.Combine(o.Dir, "ffmpeg.exe");
            await ExtractPayload("ffmpeg.exe", ffmpeg, f => progress.Report((Step.Download, f, Lang.T("Installation du moteur vidéo…"))), 173_000_000, ct);
        }
        else ffmpeg = Ffmpeg.Find();
        if (ffmpeg == null)
        {
            var sw = Stopwatch.StartNew();
            var dl = new Progress<(long done, long total)>(p =>
            {
                double frac = p.total > 0 ? (double)p.done / p.total : 0;
                double speed = p.done / Math.Max(0.5, sw.Elapsed.TotalSeconds) / (1 << 20);
                string detail = p.total > 0
                    ? Lang.F("{0} Mo sur {1} Mo · {2:0.0} Mo/s", p.done / (1 << 20), p.total / (1 << 20), speed)
                    : $"{p.done / (1 << 20)} Mo";
                if (frac >= 1) detail = Lang.T("Décompression…");
                progress.Report((Step.Download, Math.Min(frac, 0.99), detail));
            });
            ffmpeg = await Ffmpeg.DownloadAsync(dl, ct);
        }
        progress.Report((Step.Download, 1, Lang.T("Moteur vidéo prêt")));

        // 3. GPU encoder
        progress.Report((Step.Detect, 0.3, Lang.T("Recherche de ta carte graphique…")));
        var settings = Settings.Load();
        if (string.IsNullOrEmpty(settings.Encoder) || settings.Encoder == "libx264")
        {
            var exe = ffmpeg;
            var (api, enc) = await Task.Run(() => Ffmpeg.DetectEncoder(exe, settings.MonitorIndex), ct);
            settings.Encoder = enc;
            settings.CaptureApi = api == "" ? "dda" : api;
            settings.Save();
        }
        string encoderText = settings.Encoder == "" ? Lang.T("Aucune capture possible pour l'instant") : Ffmpeg.FriendlyName(settings.Encoder);
        progress.Report((Step.Detect, 1, encoderText));

        // 4. Shortcuts and registry
        progress.Report((Step.Finish, 0.2, Lang.T("Création des raccourcis…")));
        await Task.Run(() =>
        {
            CreateShortcut(StartMenuShortcut, target);
            if (o.DesktopShortcut) CreateShortcut(DesktopShortcut, target);
            else TryDelete(DesktopShortcut);

            using (var k = Registry.CurrentUser.CreateSubKey(AppKey)) k.SetValue("InstallDir", o.Dir);
            using (var k = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                k.SetValue("DisplayName", "Clipr");
                k.SetValue("DisplayVersion", Version);
                k.SetValue("Publisher", "Clipr");
                k.SetValue("DisplayIcon", target);
                k.SetValue("InstallLocation", o.Dir);
                k.SetValue("UninstallString", $"\"{target}\" --uninstall");
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                k.SetValue("EstimatedSize", (int)(new FileInfo(target).Length / 1024), RegistryValueKind.DWord);
            }
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (o.StartWithWindows) k.SetValue("Clipr", $"\"{target}\" --tray");
                else k.DeleteValue("Clipr", false);
            }
        }, ct);
        RefreshShellIcons();
        progress.Report((Step.Finish, 1, Lang.T("Tout est prêt")));
        return target;
    }

    private static void CloseRunningInstances(string dir)
    {
        foreach (var p in Process.GetProcessesByName("Clipr"))
        {
            try
            {
                if (p.Id == Environment.ProcessId) continue;
                var path = p.MainModule?.FileName;
                if (path != null && path.StartsWith(dir, StringComparison.OrdinalIgnoreCase))
                {
                    p.Kill(true);
                    p.WaitForExit(3000);
                }
            }
            catch { }
        }
    }

    private static void CreateShortcut(string lnk, string target)
    {
        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell")!;
            dynamic shell = Activator.CreateInstance(shellType)!;
            dynamic sc = shell.CreateShortcut(lnk);
            sc.TargetPath = target;
            sc.WorkingDirectory = Path.GetDirectoryName(target);
            sc.IconLocation = target + ",0";
            sc.Description = Lang.T("Enregistre tes meilleurs moments");
            sc.Save();
        }
        catch (Exception ex) { Log.Write("Shortcut: " + ex.Message); }
    }

    /// <summary>Tells Explorer to reload icons, so the new logo shows everywhere right away.</summary>
    private static void RefreshShellIcons()
    {
        try { SHChangeNotify(0x08000000 /*SHCNE_ASSOCCHANGED*/, 0, IntPtr.Zero, IntPtr.Zero); } catch { }
    }

    [System.Runtime.InteropServices.DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int eventId, int flags, IntPtr item1, IntPtr item2);

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    /// <summary>Removes everything except the user's clips.</summary>
    public static void Uninstall()
    {
        string dir = InstalledDir ?? Path.GetDirectoryName(CurrentExe)!;
        CloseRunningInstances(dir);
        TryDelete(StartMenuShortcut);
        TryDelete(DesktopShortcut);
        try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false); } catch { }
        try { Registry.CurrentUser.DeleteSubKeyTree(AppKey, false); } catch { }
        try { using var k = Registry.CurrentUser.OpenSubKey(RunKey, true); k?.DeleteValue("Clipr", false); } catch { }
        try { Directory.Delete(Log.Dir, true); } catch { }
        try
        {
            Directory.Delete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Clipr"), true);
        }
        catch { }

        // The running exe cannot delete itself: a hidden cmd finishes the job once we have exited.
        // Only our own file is deleted, and the folder only if it is then empty (never a recursive delete).
        string exe = Path.Combine(dir, "Clipr.exe");
        string ff = Path.Combine(dir, "ffmpeg.exe");
        Process.Start(new ProcessStartInfo("cmd.exe",
            $"/c ping 127.0.0.1 -n 3 > nul & del /f /q \"{exe}\" \"{ff}\" & rmdir \"{dir}\"")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            WindowStyle = ProcessWindowStyle.Hidden,
        });
    }
}
