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
        DispatcherUnhandledException += (_, ex) => { Log.Write("UI exception: " + ex.Exception); ex.Handled = true; };
        AppDomain.CurrentDomain.UnhandledException += (_, ex) => Log.Write("Unhandled: " + ex.ExceptionObject);
        var args = e.Args.Select(a => a.ToLowerInvariant()).ToHashSet();
        var startSettings = Settings.Load();
        Ui.AnimationsEnabled = startSettings.Animations;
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

        _svc = new ClipService(Dispatcher);
        _svc.ClipSaved += (path, recording) =>
        {
            if (_svc.Settings.ShowOverlay && (_window == null || !_window.IsActive))
                ToastWindow.Show(recording ? "Enregistrement sauvegardé" : "Clip sauvegardé",
                    System.IO.Path.GetFileNameWithoutExtension(path), true,
                    () => Process.Start("explorer.exe", $"/select,\"{path}\""));
        };
        _svc.RecordingChanged += () =>
        {
            if (_svc.IsRecording && _svc.Settings.ShowOverlay && (_window == null || !_window.IsActive))
                ToastWindow.Show("Enregistrement lancé", $"{Settings.HotkeyToText(_svc.Settings.RecordHotkey)} pour arrêter", true, rec: true);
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

        if (!args.Contains("--tray")) SplashWindow.Run(ShowMain);
    }

    /// <summary>Re-applies colors and swaps the window for a fresh one at the same place.</summary>
    public void RebuildWindow()
    {
        if (_svc == null || _window == null) return;
        Theme.Apply(_svc.Settings);
        var old = _window;
        var fresh = CreateWindow(old.CurrentPage);
        fresh.WindowStartupLocation = WindowStartupLocation.Manual;
        fresh.Left = old.Left; fresh.Top = old.Top; fresh.Width = old.Width; fresh.Height = old.Height;
        fresh.WindowState = old.WindowState;
        _window = fresh;
        fresh.Show();
        old.Tag = "replaced";
        old.Close();
    }

    private MainWindow CreateWindow(int page)
    {
        var w = new MainWindow(_svc!, page);
        w.Closed += (_, _) =>
        {
            if (Equals(w.Tag, "replaced")) return;
            if (_window == w) _window = null;
            if (_svc!.Settings.CloseHintShown) return;
            _svc.Settings.CloseHintShown = true;
            _svc.Settings.Save();
            ToastWindow.Show("Clipr continue en arrière-plan",
                $"{Settings.HotkeyToText(_svc.Settings.Hotkey)} pour sauver un clip. L'icône est près de l'horloge.", true);
        };
        return w;
    }

    private void ShowMain()
    {
        if (_svc == null) return;
        if (_window == null)
        {
            _window = CreateWindow(0);
            _window.Show();
        }
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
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
                ToastWindow.Show("Mise à jour disponible", $"Clipr {r.Version} est prêt. Clique pour l'installer.", true, () => ShowMain());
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
