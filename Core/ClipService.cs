using System.Windows.Threading;

namespace Clipr;

public enum CaptureState { Starting, Downloading, Detecting, Recording, Paused, Error }

/// <summary>The engine behind the UI: replay buffer, hotkey and state. Lives for the whole session.</summary>
public sealed class ClipService : IDisposable
{
    private readonly Dispatcher _ui;
    private readonly Hotkey _hotkey = new();
    private const int SaveId = 1, RecordId = 2, ShotId = 3;
    private bool _restartAfterRecording;
    private ReplayBuffer? _buffer;
    private string? _ffmpeg;
    private bool _ready;
    private DispatcherTimer? _restartDebounce;

    public Settings Settings { get; private set; } = Settings.Load();
    public CaptureState State { get; private set; } = CaptureState.Starting;
    public string StatusDetail { get; private set; } = "";
    public bool IsSaving { get; private set; }
    public string? FfmpegPath => _ffmpeg;
    public double DownloadProgress { get; private set; }

    public event Action? StateChanged;
    public event Action? SaveStarted;
    /// <summary>(path, isFreeRecording)</summary>
    public event Action<string, bool>? ClipSaved;
    /// <summary>A screenshot was saved (path).</summary>
    public event Action<string>? ShotSaved;
    public bool IsTakingShot { get; private set; }
    public event Action? RecordingChanged;
    /// <summary>Raised after any settings change (from any page).</summary>
    public event Action? SettingsChanged;

    public bool IsRecording => _buffer?.IsRecording == true;
    public TimeSpan RecordingElapsed => _buffer?.RecordingElapsed ?? TimeSpan.Zero;
    public bool IsFinishingRecording { get; private set; }
    public event Action<string>? ErrorRaised;

    /// <summary>The running service (the preview needs the engine and the encoder for its exports).</summary>
    public static ClipService? Current { get; private set; }

    public ClipService(Dispatcher ui)
    {
        _ui = ui;
        Current = this;
        ReplayBuffer.ResetCarry(); // pieces from a previous session are too old to be useful
        Sounds.Configure(Settings);
        ClipLibrary.ClipsRoot = Settings.OutputFolder;
        SetGains(Settings);
        ClipLibrary.MigrateShots(Settings.OutputFolder);
        GameDetector.StartWatching();
        _hotkey.Pressed += id => { if (id == SaveId) SaveClip(); else if (id == RecordId) ToggleRecording(); else if (id == ShotId) TakeScreenshot(); };
        RegisterHotkey();
    }

    public async Task InitAsync()
    {
        try
        {
            _ffmpeg = Ffmpeg.Find();
            if (_ffmpeg == null)
            {
                SetState(CaptureState.Downloading, Lang.T("Téléchargement du moteur vidéo…"));
                var progress = new Progress<(long done, long total)>(p =>
                {
                    DownloadProgress = p.total > 0 ? (double)p.done / p.total : 0;
                    SetState(CaptureState.Downloading, Lang.F("Téléchargement du moteur vidéo… {0:P0}", DownloadProgress));
                });
                _ffmpeg = await Ffmpeg.DownloadAsync(progress, CancellationToken.None);
            }

            // No encoder yet, or stuck on the CPU one (e.g. after a driver or engine update): try the GPU again.
            if (string.IsNullOrEmpty(Settings.Encoder) || Settings.Encoder == "libx264" || Settings.CaptureApi == "gdi")
            {
                SetState(CaptureState.Detecting, Lang.T("Détection de ta carte graphique…"));
                var exe = _ffmpeg;
                int monitor = Settings.MonitorIndex;
                var (api, enc) = await Task.Run(() => Ffmpeg.DetectEncoder(exe, monitor));
                Settings.Encoder = enc;
                Settings.CaptureApi = api == "" ? "dda" : api;
                if (Settings.Encoder == "")
                {
                    SetState(CaptureState.Error, Lang.T("Impossible de capturer l'écran."));
                    RaiseError(Lang.T("Impossible de capturer l'écran. Le journal est dans ") + Path.Combine(Log.Dir, "log.txt"));
                    return;
                }
                Settings.Save();
            }

            _ready = true;
            if (State != CaptureState.Paused) StartCapture(playSound: false);
        }
        catch (Exception ex)
        {
            Log.Write("Init failed: " + ex);
            SetState(CaptureState.Error, Lang.T("Démarrage impossible."));
            RaiseError(Lang.T("Démarrage impossible : ") + ex.Message);
        }
    }

    private void StartCapture(bool playSound)
    {
        StopCapture();
        if (!_ready || _ffmpeg == null) return;
        try
        {
            _buffer = new ReplayBuffer(_ffmpeg, Settings);
            _buffer.Failed += msg => _ui.BeginInvoke(() =>
            {
                // stops over and over right away: maybe the screen moved to another graphics chip (laptop
                // plugged in, new driver, screen added): look for a working capture path again, once
                if (!_redetected && (DateTime.UtcNow - _captureStarted).TotalMinutes < 3)
                {
                    _redetected = true;
                    Log.Write("Capture keeps failing: detecting the capture path again");
                    StopCapture();
                    Settings.Encoder = "";
                    _ready = false;
                    _ = InitAsync();
                    return;
                }
                SetState(CaptureState.Error, Lang.T("La capture s'est arrêtée, Clipr réessaie tout seul."));
                // tell the user once, then keep trying quietly (lock screen, driver reset, game in exclusive mode…)
                if (!_retrying) RaiseError(msg);
                ScheduleRetry();
            });
            _captureStarted = DateTime.UtcNow;
            _buffer.Start();
            SetState(CaptureState.Recording, "");
            _retryTimer?.Stop();
            var started = _buffer;
            Task.Delay(60000).ContinueWith(_ => _ui.BeginInvoke(() => { if (_buffer == started && State == CaptureState.Recording) _retrying = false; }));
        }
        catch (Exception ex)
        {
            Log.Write("Start failed: " + ex);
            SetState(CaptureState.Error, Lang.T("La capture n'a pas pu démarrer."));
            RaiseError(Lang.T("La capture n'a pas pu démarrer : ") + ex.Message);
        }
    }

    private static void SetGains(Settings s)
    {
        AudioLoopback.SystemGain = s.SystemVolume / 100f;
        AudioLoopback.MicGain = s.MicVolume / 100f;
    }

    private bool _retrying, _redetected;
    private DateTime _captureStarted;
    private DispatcherTimer? _retryTimer;
    private bool _systemHooks;

    /// <summary>Retries the capture every 10 s while it is broken, and right away when the screen comes back.</summary>
    private void ScheduleRetry()
    {
        _retrying = true;
        if (!_systemHooks)
        {
            _systemHooks = true;
            Microsoft.Win32.SystemEvents.SessionSwitch += (_, e) =>
            {
                if (e.Reason is Microsoft.Win32.SessionSwitchReason.SessionUnlock or Microsoft.Win32.SessionSwitchReason.ConsoleConnect)
                    _ui.BeginInvoke(RetryNow);
            };
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (_, _) => _ui.BeginInvoke(RetryNow);
            Microsoft.Win32.SystemEvents.PowerModeChanged += (_, e) =>
            {
                if (e.Mode == Microsoft.Win32.PowerModes.Resume) _ui.BeginInvoke(RetryNow);
            };
        }
        _retryTimer ??= new DispatcherTimer(TimeSpan.FromSeconds(10), DispatcherPriority.Background, (_, _) => RetryNow(), _ui);
        _retryTimer.Start();
    }

    /// <summary>Restarts a broken capture (button on the home page, timer, screen unlocked…).</summary>
    public void RetryNow()
    {
        if (State != CaptureState.Error || !_ready) { _retryTimer?.Stop(); return; }
        Log.Write("Retrying capture");
        StartCapture(playSound: false);
    }

    private void StopCapture()
    {
        if (_buffer?.IsRecording == true) FinishRecording(_buffer, wait: true);
        _buffer?.Dispose();
        _buffer = null;
    }

    public void SetPaused(bool paused)
    {
        if (paused == (State == CaptureState.Paused)) return;
        if (!paused && !_ready) { SetState(CaptureState.Starting, ""); return; }
        if (paused)
        {
            StopCapture();
            Sounds.Play(Sfx.Pause);
            SetState(CaptureState.Paused, "");
           
        }
        else
        {
            SetState(CaptureState.Starting, "");
            Sounds.Play(Sfx.Resume);
            StartCapture(playSound: true);
        }
    }

    public void SaveClip()
    {
        if (IsSaving || _buffer == null || State != CaptureState.Recording) return;
        IsSaving = true;
        SaveStarted?.Invoke();
        var buffer = _buffer;
        var ffmpeg = _ffmpeg!;
        var game = Settings.SortByGame ? GameDetector.Current() : null;
        string root = Settings.OutputFolder;
        Task.Run(() =>
        {
            Thread.Sleep(1000); // include the moment the key was pressed
            var path = buffer.SaveClip();
            path = SortByGame(root, path, game);
            try { ClipLibrary.EnsureThumbnail(ffmpeg, path); } catch { }
            return path;
        }).ContinueWith(t => _ui.BeginInvoke(() =>
        {
            IsSaving = false;
            if (t.IsFaulted)
            {
                RaiseError(t.Exception!.GetBaseException().Message);
                return;
            }
            Sounds.Play(Sfx.Clip);
            ClipSaved?.Invoke(t.Result, false);
        }));
    }

    private DateTime _recordingSince;
    private GameDetector.Game? _recordingGame;

    /// <summary>Moves a new file into its game's folder; never fails the save.</summary>
    private static string SortByGame(string root, string path, GameDetector.Game? game)
    {
        if (game == null) return path;
        try
        {
            var to = ClipLibrary.FileIntoGame(root, path, game);
            Log.Write($"Rangé dans « {game.Name} » ({Path.GetFileName(game.ExePath)})");
            return to;
        }
        catch (Exception ex) { Log.Write("Sort by game: " + ex.Message); return path; }
    }

    /// <summary>Saves a PNG of the captured screen in the clips folder.</summary>
    public void TakeScreenshot()
    {
        if (IsTakingShot) return;
        IsTakingShot = true;
        var ffmpeg = _ffmpeg;
        int monitor = Settings.MonitorIndex;
        string folder = ClipLibrary.ShotsDir(Settings.OutputFolder);
        var game = Settings.SortByGame ? GameDetector.Current() : null;
        Task.Run(() =>
        {
            Directory.CreateDirectory(folder);
            string stamp = DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss", System.Globalization.CultureInfo.InvariantCulture);
            string path = Path.Combine(folder, $"Capture {stamp}.png");
            for (int i = 2; File.Exists(path); i++) path = Path.Combine(folder, $"Capture {stamp} ({i}).png");
            if (!(ffmpeg != null && Ffmpeg.Screenshot(ffmpeg, monitor, path)))
                GdiScreenshot(monitor, path); // fallback: plain desktop copy
            return SortByGame(folder, path, game);
        }).ContinueWith(t => _ui.BeginInvoke(() =>
        {
            IsTakingShot = false;
            if (t.IsFaulted) { RaiseError(Lang.T("Capture d'écran impossible : ") + t.Exception!.GetBaseException().Message); return; }
            Sounds.Play(Sfx.Shot);
            ShotSaved?.Invoke(t.Result);
        }));
    }

    private static void GdiScreenshot(int monitor, string path)
    {
        var screens = System.Windows.Forms.Screen.AllScreens;
        var screen = monitor >= 0 && monitor < screens.Length ? screens[monitor] : System.Windows.Forms.Screen.PrimaryScreen!;
        var b = screen.Bounds;
        using var bmp = new System.Drawing.Bitmap(b.Width, b.Height);
        using (var g = System.Drawing.Graphics.FromImage(bmp)) g.CopyFromScreen(b.Location, System.Drawing.Point.Empty, b.Size);
        bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
    }

    public void ToggleRecording()
    {
        if (_buffer == null || State != CaptureState.Recording || IsFinishingRecording) return;
        if (_buffer.IsRecording) { FinishRecording(_buffer, wait: false); return; }
        try
        {
            _buffer.StartRecording();
            _recordingSince = DateTime.UtcNow;
            _recordingGame = GameDetector.Current(TimeSpan.FromSeconds(30));
            Sounds.Play(Sfx.RecStart);
            RecordingChanged?.Invoke();
            StateChanged?.Invoke();
        }
        catch (Exception ex) { RaiseError(ex.Message); }
    }

    private void FinishRecording(ReplayBuffer buffer, bool wait)
    {
        IsFinishingRecording = true;
        Sounds.Play(Sfx.RecStop);
        RecordingChanged?.Invoke();
        var ffmpeg = _ffmpeg!;
        var game = Settings.SortByGame ? GameDetector.SeenSince(_recordingSince) ?? _recordingGame : null;
        string root = Settings.OutputFolder;
        var task = Task.Run(() =>
        {
            Thread.Sleep(600); // let the last frames reach the disk
            var path = buffer.StopRecording();
            path = SortByGame(root, path, game);
            try { ClipLibrary.EnsureThumbnail(ffmpeg, path); } catch { }
            return path;
        });
        if (wait) { try { task.Wait(); } catch { } }
        task.ContinueWith(t => _ui.BeginInvoke(() =>
        {
            IsFinishingRecording = false;
            if (_restartAfterRecording && !wait) { _restartAfterRecording = false; StartCapture(playSound: false); }
            RecordingChanged?.Invoke();
            StateChanged?.Invoke();
            if (t.IsFaulted) { RaiseError(t.Exception!.GetBaseException().Message); return; }
            ClipSaved?.Invoke(t.Result, true);
        }));
    }

    /// <summary>Applies new settings; capture restarts (debounced) only when needed.</summary>
    public void ApplySettings(Settings updated, bool redetect = false)
    {
        var old = Settings;
        Settings = updated;
        Sounds.Configure(updated);
        ClipLibrary.ClipsRoot = updated.OutputFolder;
        SetGains(updated);
        if (redetect || old.MonitorIndex != updated.MonitorIndex) Settings.Encoder = "";
        if (updated.FormatDiffers(old)) ReplayBuffer.ResetCarry();
        Settings.Save();
        if (old.Hotkey != updated.Hotkey || old.RecordHotkey != updated.RecordHotkey || old.ShotHotkey != updated.ShotHotkey) RegisterHotkey();
        SettingsChanged?.Invoke();

        if (Settings.Encoder == "")
        {
            _ready = false;
            StopCapture();
            _ = InitAsync();
            return;
        }
        if (updated.CaptureDiffers(old) && IsRecording) _restartAfterRecording = true;
        else if (updated.CaptureDiffers(old) && State is CaptureState.Recording or CaptureState.Error)
        {
            _restartDebounce?.Stop();
            _restartDebounce = new DispatcherTimer(TimeSpan.FromMilliseconds(700), DispatcherPriority.Normal,
                (_, _) => { _restartDebounce!.Stop(); StartCapture(playSound: false); }, _ui);
            _restartDebounce.Start();
        }
        StateChanged?.Invoke();
    }

    public void SuspendHotkey() => _hotkey.UnregisterAll();
    public void RegisterHotkey()
    {
        if (!_hotkey.Register(SaveId, Settings.Hotkey))
            RaiseError(Lang.F("Le raccourci {0} est déjà utilisé par une autre app. Choisis-en un autre dans les paramètres.", Settings.HotkeyToText(Settings.Hotkey)));
        if (Settings.RecordHotkey != Settings.Hotkey && !_hotkey.Register(RecordId, Settings.RecordHotkey))
            RaiseError(Lang.F("Le raccourci {0} est déjà utilisé par une autre app.", Settings.HotkeyToText(Settings.RecordHotkey)));
        if (Settings.ShotHotkey != Settings.Hotkey && Settings.ShotHotkey != Settings.RecordHotkey && !_hotkey.Register(ShotId, Settings.ShotHotkey))
            RaiseError(Lang.F("Le raccourci {0} est déjà utilisé par une autre app.", Settings.HotkeyToText(Settings.ShotHotkey)));
    }

    private void SetState(CaptureState s, string detail)
    {
        State = s;
        StatusDetail = detail;
        StateChanged?.Invoke();
    }

    private void RaiseError(string msg)
    {
        Log.Write("Error: " + msg);
        Sounds.Play(Sfx.Error);
        ErrorRaised?.Invoke(msg);
    }

    public void Dispose()
    {
        StopCapture();
        _hotkey.Dispose();
    }
}
