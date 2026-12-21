using System.Windows;
using Clipr.UI;

namespace Clipr;

public partial class App : Application
{
    private Mutex? _mutex;
    private EventWaitHandle? _showSignal;
    private ClipService? _svc;
    private Tray? _tray;
    private MainWindow? _window;
    private System.Windows.Threading.DispatcherTimer? _updateTimer;

    public Updater.Release? PendingUpdate { get; private set; }
    public event Action? UpdateFound;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try { StartupCore(e); }
        catch (Exception ex) { Fatal(ex); }
    }

    /// <summary>Never stay alive invisible in the background: log, tell the user, quit.</summary>
    private void Fatal(Exception ex)
    {
        Log.Write("Startup failed: " + ex);
        try { MessageBox.Show(Lang.T("Clipr n'a pas pu démarrer.\n\n") + ex.Message + "\n\nDétails dans %LOCALAPPDATA%\\Clipr\\log.txt", "Clipr", MessageBoxButton.OK, MessageBoxImage.Error); } catch { }
        try { _tray?.Dispose(); _svc?.Dispose(); } catch { }
        Shutdown(1);
    }

    private void StartupCore(StartupEventArgs e)
    {
        DispatcherUnhandledException += (_, ex) => { Log.Write("UI exception: " + ex.Exception); ex.Handled = true; };
        AppDomain.CurrentDomain.UnhandledException += (_, ex) => { Log.Write("Unhandled: " + ex.ExceptionObject); Report.MarkCrash(ex.ExceptionObject?.ToString() ?? ""); };
        Log.Write($"Clipr {Updater.Current} démarré ({Environment.OSVersion.VersionString})");
        var args = e.Args.Select(a => a.ToLowerInvariant()).ToHashSet();
        SmoothAnimations();
        var startSettings = Settings.Load();
        Ui.AnimationsEnabled = startSettings.Animations;
        Lang.Set(startSettings.Language);
        Sounds.Configure(startSettings);
        Theme.Apply(startSettings);

        if (args.Contains("--uninstall"))
        {
            new UninstallWindow().Show();
            ShutdownMode = ShutdownMode.OnLastWindowClose;
            return;
        }

        // Clipr-Setup.exe, or Clipr.exe outside its install folder: show the installer.
#if SETUP
        bool installer = true;
#else
        bool installer = !args.Contains("--portable") && !Installer.IsRunningInstalled;
#endif
        if (installer)
        {
            bool update = args.Contains("--update");
            void ShowSetup()
            {
                ShutdownMode = ShutdownMode.OnLastWindowClose;
                new SetupWindow(update).Show();
            }
            if (update) ShowSetup(); else SplashWindow.Run(ShowSetup);
            return;
        }

        _mutex = new Mutex(true, "Clipr.SingleInstance", out bool first);
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "Clipr.ShowWindow");
        if (!first)
        {
            _showSignal.Set(); // ask the running Clipr to show its window
            Shutdown();
            return;
        }
        new Thread(() =>
        {
            while (_showSignal.WaitOne())
                Dispatcher.BeginInvoke(() => ShowMain());
        }) { IsBackground = true, Name = "Clipr show signal" }.Start();

        // The splash goes on screen first; the rest starts once it has been drawn.
        SplashWindow? splash = args.Contains("--tray") ? null : SplashWindow.Begin();
        _opening = splash != null;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () =>
        {
            try { StartApp(splash); }
            catch (Exception ex) { Fatal(ex); }
        });
    }

    private void StartApp(SplashWindow? splash)
    {
        _svc = new ClipService(Dispatcher);
        // "Roblox · Clip 2026-12-20 …" when it was filed in a game's folder
        string Where(string path)
        {
            string name = System.IO.Path.GetFileNameWithoutExtension(path);
            string dir = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(path) ?? "") ?? "";
            string root = System.IO.Path.GetFileName(_svc.Settings.OutputFolder.TrimEnd('\\', '/'));
            return dir.Length > 0 && dir != root && dir != ClipLibrary.ShotsFolderName ? $"{dir} · {name}" : name;
        }
        _svc.ClipSaved += (path, recording) =>
        {
            if (_svc.Settings.ShowOverlay && (_window == null || !_window.IsActive))
                ToastWindow.Show(recording ? Lang.T("Enregistrement sauvegardé") : Lang.T("Clip sauvegardé"),
                    Where(path), true,
                    () => Process.Start("explorer.exe", $"/select,\"{path}\""));
        };
        _svc.ShotSaved += path =>
        {
            if (_svc.Settings.ShowOverlay && (_window == null || !_window.IsActive))
                ToastWindow.Show(Lang.T("Capture d'écran sauvegardée"), Where(path), true,
                    () => Process.Start("explorer.exe", $"/select,\"{path}\""));
        };
        _svc.RecordingChanged += () =>
        {
            if (_svc.IsRecording && _svc.Settings.ShowOverlay && (_window == null || !_window.IsActive))
                ToastWindow.Show(Lang.T("Enregistrement lancé"), Lang.F("{0} pour arrêter", Settings.HotkeyToText(_svc.Settings.RecordHotkey)), true, rec: true);
        };
        _svc.ErrorRaised += msg =>
        {
            if (_window == null) ToastWindow.Show("Clipr", msg, false, () => ShowMain());
        };
        _tray = new Tray(_svc);
        _tray.OpenRequested += () => ShowMain();
        _tray.QuitRequested += Quit;
        _ = _svc.InitAsync();
        StartUpdateChecks();
        if (Report.TakeCrashMark())
        {
            var svc = _svc;
            Dispatcher.BeginInvoke(() => ToastWindow.Show(Lang.T("Clipr s'est fermé par erreur"), Lang.T("Clique pour envoyer le rapport et m'aider à corriger."), false,
                () => { try { Report.Create(svc.Settings); } catch (Exception ex) { Log.Write("Report: " + ex.Message); } }),
                System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }

        splash?.Finish(() => { _opening = false; ShowMain(withSplash: false); });
    }

    /// <summary>WPF animates at 60 fps by default: follow the screen's refresh rate (120/144 Hz…) instead.</summary>
    private static void SmoothAnimations()
    {
        int hz = 60;
        try
        {
            var dm = new DEVMODE { dmSize = (short)System.Runtime.InteropServices.Marshal.SizeOf<DEVMODE>() };
            if (EnumDisplaySettings(null, -1, ref dm) && dm.dmDisplayFrequency > 1) hz = dm.dmDisplayFrequency;
        }
        catch { }
        System.Windows.Media.Animation.Timeline.DesiredFrameRateProperty.OverrideMetadata(
            typeof(System.Windows.Media.Animation.Timeline), new FrameworkPropertyMetadata { DefaultValue = Math.Clamp(hz, 60, 240) });
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern bool EnumDisplaySettings(string? deviceName, int modeNum, ref DEVMODE devMode);

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private struct DEVMODE
    {
        [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
    }

    private MainWindow CreateWindow(int page)
    {
        var w = new MainWindow(_svc!, page);
        w.Closed += (_, _) =>
        {
            if (_window == w) _window = null;
            if (_reopening || _svc!.Settings.CloseHintShown) return;
            _svc.Settings.CloseHintShown = true;
            _svc.Settings.Save();
            ToastWindow.Show(Lang.T("Clipr continue en arrière-plan"),
                Lang.F("{0} pour sauver un clip. L'icône est près de l'horloge.", Settings.HotkeyToText(_svc.Settings.Hotkey)), true);
        };
        return w;
    }

    private void ShowMain(bool withSplash = true)
    {
        if (_svc == null) return;
        if (_window == null)
        {
            // opening from the tray / a shortcut: same loading logo as a cold start
            if (_opening) return; // the loading logo is already on screen
            if (withSplash)
            {
                _opening = true;
                SplashWindow.Run(() => { _opening = false; ShowMain(withSplash: false); }, 700);
                return;
            }
            if (_window == null)
            {
                _window = CreateWindow(0);
                _window.Show();
            }
        }
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    private bool _opening, _reopening;

    /// <summary>Rebuilds the main window in place (after a language change), on the given page.</summary>
    public void ReopenMain(int page)
    {
        var old = _window;
        if (old == null || _svc == null) return;
        var w = CreateWindow(page);
        w.WindowStartupLocation = WindowStartupLocation.Manual;
        w.Left = old.Left; w.Top = old.Top; w.Width = old.Width; w.Height = old.Height;
        _window = w;
        w.Show();
        if (old.WindowState == WindowState.Maximized) w.WindowState = WindowState.Maximized;
        _reopening = true;
        try { old.Close(); } finally { _reopening = false; }
        _tray?.Refresh();
    }

    // ---------------- Updates ----------------

    private void StartUpdateChecks()
    {
        _ = CheckForUpdateAsync(silent: true, delayMs: 5000);
        _updateTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromHours(6) };
        _updateTimer.Tick += (_, _) => _ = CheckForUpdateAsync(silent: true, delayMs: 0);
        _updateTimer.Start();
    }

    /// <summary>Returns true when an update is available.</summary>
    public async Task<bool> CheckForUpdateAsync(bool silent, int delayMs)
    {
        if (delayMs > 0) await Task.Delay(delayMs);
        var r = await Updater.CheckAsync();
        if (r == null) return false;
        bool isNew = PendingUpdate == null || PendingUpdate.Version != r.Version;
        PendingUpdate = r;
        if (isNew)
        {
            UpdateFound?.Invoke();
            if (_window == null && silent)
                ToastWindow.Show(Lang.T("Mise à jour disponible"), Lang.F("Clipr {0} est prêt. Clique pour l'installer.", r.Version), true, () => ShowMain());
        }
        return true;
    }

    /// <summary>The new installer takes over: stop capture cleanly and leave.</summary>
    public void QuitForUpdate() => Quit();

    private void Quit()
    {
        _window?.Close();
        _tray?.Dispose();
        _svc?.Dispose();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        _svc?.Dispose();
        base.OnExit(e);
    }
}
