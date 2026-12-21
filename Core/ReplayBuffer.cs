using System.Globalization;
using System.Text;

namespace Clipr;

/// <summary>
/// Keeps the last N seconds of the screen in small 2-second files that are recycled in a loop
/// (ffmpeg's segment muxer with segment_wrap), so disk use stays tiny and constant.
/// Capture runs on the GPU (Desktop Duplication via ddagrab) and encoding on the GPU encoder when available.
/// </summary>
public sealed class ReplayBuffer : IDisposable
{
    private const int SegmentSeconds = 2;

    private readonly string _ffmpeg;
    private readonly Settings _s;
    private readonly string _bufferDir = Path.Combine(Log.Dir, "buffer");
    private string ListPath => Path.Combine(_bufferDir, "segments.csv");
    private int _wrap;
    private Process? _proc;
    private AudioLoopback? _audio;
    private readonly StringBuilder _lastErrors = new();
    private bool _stopping;
    private int _restartsInARow;
    private readonly System.Threading.Timer _restartTimer;
    private DateTime _startedAt;

    public event Action<string>? Failed;
    public bool Running => _proc is { HasExited: false };

    public ReplayBuffer(string ffmpeg, Settings settings)
    {
        _ffmpeg = ffmpeg;
        _s = settings;
        _restartTimer = new System.Threading.Timer(_ => SafeStart(), null, Timeout.Infinite, Timeout.Infinite);
        _watchdog = new System.Threading.Timer(_ => Watch(), null, 5000, 5000);
    }

    private readonly System.Threading.Timer _watchdog;
    private string? _defaultOutput;

    /// <summary>
    /// ffmpeg can stay alive but stop writing (screen or audio device lost): then no clip and no recording
    /// can be made. If no new piece appeared for a while, or the default sound output changed, start again.
    /// </summary>
    private void Watch()
    {
        try
        {
            var p = _proc;
            if (_stopping || p == null || p.HasExited || (DateTime.UtcNow - _startedAt).TotalSeconds < 20) return;
            var last = File.Exists(ListPath) ? File.GetLastWriteTimeUtc(ListPath) : _startedAt;
            if (last < _startedAt) last = _startedAt;
            string? reason = null;
            if ((DateTime.UtcNow - last).TotalSeconds > 12) reason = "plus rien n'est écrit depuis " + (int)(DateTime.UtcNow - last).TotalSeconds + " s";
            else if (_s.HasAudio && string.IsNullOrEmpty(_s.OutputDevice))
            {
                string now = DefaultOutputId();
                if (_defaultOutput != null && now != _defaultOutput) reason = "la sortie audio par défaut a changé";
            }
            if (reason == null) return;
            Log.Write("Watchdog: " + reason + ", la capture redémarre.");
            try { p.Kill(true); } catch { } // OnExited restarts it
        }
        catch (Exception ex) { Log.Write("Watchdog: " + ex.Message); }
    }

    private static string DefaultOutputId()
    {
        try
        {
            using var en = new NAudio.CoreAudioApi.MMDeviceEnumerator();
            return en.GetDefaultAudioEndpoint(NAudio.CoreAudioApi.DataFlow.Render, NAudio.CoreAudioApi.Role.Multimedia).ID;
        }
        catch { return ""; }
    }

    /// <summary>Typical and maximum video bitrate (kbit/s) and quality target for a quality / frame rate.</summary>
    public static (int target, int max, int cq) RateFor(Quality q, int fps)
    {
        var (target, max, cq) = q switch
        {
            Quality.Faible => (4000, 6000, 30),
            Quality.Haute => (14000, 22000, 21),
            _ => (8000, 12000, 25),
        };
        double k = fps switch { <= 30 => 0.67, <= 60 => 1.0, <= 120 => 1.6, _ => 1.8 };
        return ((int)(target * k), (int)(max * k), cq);
    }

    /// <summary>The buffer always holds at least a minute, so switching between short durations needs no restart.</summary>
    public static int CapacitySeconds(int clipSeconds) => Math.Max(clipSeconds, 60);

    // ---------------- Carry-over ----------------
    // A restart of ffmpeg (settings change, game switching to fullscreen, screen mode change…) used to wipe
    // the buffer, so a clip saved right after was only a few seconds long. The pieces recorded before the
    // restart are now moved aside and still used when a clip is saved.

    private static volatile bool _discardPrevious;
    private static string CarryDir => Path.Combine(Log.Dir, "carry");

    /// <summary>Forget the pieces kept from previous runs (the video format changed, or Clipr just started).</summary>
    public static void ResetCarry()
    {
        _discardPrevious = true; // the buffer of the run being replaced has the old format too
        try { if (Directory.Exists(CarryDir)) Directory.Delete(CarryDir, true); } catch (Exception ex) { Log.Write("Reset carry: " + ex.Message); }
    }

    private void KeepPreviousPieces()
    {
        try
        {
            if (_discardPrevious) { _discardPrevious = false; return; }
            if (!File.Exists(ListPath)) return;
            var entries = ReadEntries();
            var pieces = entries.Select(e => e.Path).Where(File.Exists).ToList();
            if (pieces.Count == 0) return;
            string current = CurrentSegment(pieces);
            if (File.Exists(current) && new FileInfo(current).Length > 0 && !pieces.Contains(current)
                && File.GetLastWriteTimeUtc(current) >= File.GetLastWriteTimeUtc(pieces[^1]))
                pieces.Add(current);
            if (pieces.Count == 0) return;
            Directory.CreateDirectory(CarryDir);
            long batch = DateTime.UtcNow.Ticks;
            int i = 0;
            foreach (var piece in pieces.Where(File.Exists))
                File.Move(piece, Path.Combine(CarryDir, $"{batch:D20}_{i++:D3}.ts"), overwrite: true);
            // only the last few minutes are worth keeping
            var all = Directory.GetFiles(CarryDir, "*.ts").OrderBy(f => f, StringComparer.Ordinal).ToList();
            var cutoff = DateTime.Now.AddSeconds(-(CapacitySeconds(300) + 30));
            foreach (var f in all.Take(Math.Max(0, all.Count - 160)).Concat(all.Where(f => File.GetLastWriteTime(f) < cutoff)))
                try { File.Delete(f); } catch { }
        }
        catch (Exception ex) { Log.Write("Keep pieces: " + ex.Message); }
    }

    /// <summary>Recent pieces from before the last restart(s), oldest first.</summary>
    private List<string> CarriedPieces(double maxAgeSeconds)
    {
        if (!Directory.Exists(CarryDir)) return new List<string>();
        var cutoff = DateTime.Now.AddSeconds(-maxAgeSeconds);
        return Directory.GetFiles(CarryDir, "*.ts")
            .Where(f => File.GetLastWriteTime(f) >= cutoff && new FileInfo(f).Length > 0)
            .OrderBy(f => f, StringComparer.Ordinal).ToList();
    }

    private int CapacityWrap() => (int)Math.Ceiling(CapacitySeconds(_s.ClipSeconds) / (double)SegmentSeconds) + 4;

    public void Start()
    {
        _stopping = false;
        lock (_lastErrors) _lastErrors.Clear();
        Directory.CreateDirectory(_bufferDir);
        if (_rec != null) Harvest(); // keep what was recorded before a restart
        _generation++;
        if (_wrap == 0) _wrap = CapacityWrap(); // needed to find the piece being written by the previous run
        KeepPreviousPieces();
        foreach (var f in Directory.GetFiles(_bufferDir)) { try { File.Delete(f); } catch { } }

        _audio = null;
        if (_s.HasAudio)
        {
            try { _audio = new AudioLoopback(_s.OutputDevice, _s.RecordSystemAudio, _s.RecordMic ? _s.MicDevice : null, _s.SeparateTracks); }
            catch (Exception ex) { Log.Write("Audio unavailable, video only: " + ex.Message); }
        }

        int fps = _s.Fps;
        int gop = fps * SegmentSeconds;
        int wrap = _wrap = CapacityWrap();

        var a = new StringBuilder("-hide_banner -loglevel warning ");
        if (_audio != null)
            a.Append($"{_audio.FfmpegInputFormat} -i \"{_audio.PipePath}\" ");
        var (vin, graph) = Ffmpeg.VideoSource(_s.CaptureApi, _s.MonitorIndex, fps, true, _s.Encoder, _audio != null ? 1 : 0);
        a.Append(vin);
        if (_audio is { Split: true })
        {
            // three tracks: everything (what players play), the game alone, the mic alone
            graph += ";[0:a]asplit=3[s0][s1][s2];[s0]pan=stereo|c0=c0|c1=c1[a0];[s1]pan=stereo|c0=c2|c1=c3[a1];[s2]pan=stereo|c0=c4|c1=c5[a2]";
        }
        a.Append($"-filter_complex \"{graph}\" ");
        a.Append("-map \"[v]\" ");
        // keep ddagrab's real capture times: with the default constant rate, ffmpeg duplicated frames
        // to fill every hiccup (thousands at once after a stall) and the encoder fell behind real time
        a.Append("-fps_mode:v vfr ");
        if (_audio is { Split: true })
            a.Append("-map \"[a0]\" -map \"[a1]\" -map \"[a2]\" -c:a aac -b:a 128k " +
                     "-metadata:s:a:0 title=\"Jeu + micro\" -metadata:s:a:1 title=\"Jeu\" -metadata:s:a:2 title=\"Micro\" ");
        else if (_audio != null) a.Append("-map 0:a -c:a aac -b:a 128k ");
        var (target, max, cq) = RateFor(_s.Quality, _s.Fps);
        a.Append(Ffmpeg.EncoderArgs(_s.Encoder, target, max, cq, gop)).Append(' ');
        a.Append($"-force_key_frames \"expr:gte(t,n_forced*{SegmentSeconds})\" ");
        a.Append($"-f segment -segment_time {SegmentSeconds} -segment_wrap {wrap} -segment_format mpegts -reset_timestamps 1 ");
        a.Append($"-segment_list \"{ListPath}\" -segment_list_type csv -segment_list_size {wrap} ");
        a.Append($"\"{Path.Combine(_bufferDir, "buf_%03d.ts")}\"");

        var psi = new ProcessStartInfo(_ffmpeg, a.ToString())
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardError = true,
        };
        Log.Write("Start: ffmpeg " + psi.Arguments);

        var audio = _audio;
        audio?.Start();
        var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
        p.ErrorDataReceived += (_, e) =>
        {
            if (e.Data == null) return;
            lock (_lastErrors)
            {
                _lastErrors.AppendLine(e.Data);
                if (_lastErrors.Length > 4000) _lastErrors.Remove(0, _lastErrors.Length - 4000);
            }
        };
        p.Exited += (sender, e) => { audio?.Dispose(); OnExited(sender, e); };
        p.Start();
        Job.Add(p);
        p.BeginErrorReadLine();
        // above normal: a game hogging the CPU must not starve the capture (that gave 5 fps videos);
        // the heavy work (capture and encoding) runs on the GPU, so this costs the game nothing
        try { p.PriorityClass = ProcessPriorityClass.AboveNormal; } catch { }
        _proc = p;
        _startedAt = DateTime.UtcNow;
        _defaultOutput = _s.HasAudio && string.IsNullOrEmpty(_s.OutputDevice) ? DefaultOutputId() : null;
    }

    private void SafeStart()
    {
        try { if (!_stopping) Start(); }
        catch (Exception ex) { Log.Write("Restart failed: " + ex); Failed?.Invoke(ex.Message); }
    }

    private void OnExited(object? sender, EventArgs e)
    {
        if (_stopping) return;

        string errs;
        lock (_lastErrors) errs = _lastErrors.ToString();
        Log.Write($"ffmpeg stopped unexpectedly (code {((Process)sender!).ExitCode}):\n{errs}");

        // Screen mode changes (resolution, UAC prompt, exclusive fullscreen) can stop the capture: restart it.
        if ((DateTime.UtcNow - _startedAt).TotalSeconds > 30) _restartsInARow = 0;
        _restartsInARow++;
        if (_restartsInARow > 5)
        {
            Failed?.Invoke(Lang.T("La capture s'arrête en boucle. Détails dans ") + Path.Combine(Log.Dir, "log.txt"));
            return;
        }
        _restartTimer.Change(2000 * _restartsInARow, Timeout.Infinite);
    }

    public void Stop()
    {
        _stopping = true;
        _restartTimer.Change(Timeout.Infinite, Timeout.Infinite);
        var p = _proc;
        _proc = null;
        if (p != null && !p.HasExited)
        {
            try { p.StandardInput.Write('q'); p.StandardInput.Flush(); } catch { }
            if (!p.WaitForExit(3000)) { try { p.Kill(true); } catch { } }
        }
        p?.Dispose();
        _audio?.Dispose(); // also disposed by the exit handler; Dispose is idempotent
        _audio = null;
    }

    /// <summary>Joins the most recent segments into an MP4 (no re-encoding, takes about a second).</summary>
    public string SaveClip()
    {
        // the capture may be restarting right now (settings change, screen change): wait a little for it
        for (int i = 0; i < 40 && !Running && !_stopping; i++) Thread.Sleep(150);
        if (!Running)
        {
            var only = CarriedPieces(_s.ClipSeconds + 20);
            int keep = (int)Math.Ceiling(_s.ClipSeconds / (double)SegmentSeconds);
            if (only.Count == 0) throw new InvalidOperationException(Lang.T("La capture n'est pas active."));
            return Join(only.Skip(Math.Max(0, only.Count - keep)).ToList(), "Clip");
        }

        // ffmpeg keeps an ordered list of finished segments; the one being written is the next index.
        var finished = ReadSegmentList();
        var segments = new List<string>();
        int needed = (int)Math.Ceiling(_s.ClipSeconds / (double)SegmentSeconds);
        segments.AddRange(finished.Skip(Math.Max(0, finished.Count - needed)));
        string current = CurrentSegment(finished);
        if (File.Exists(current) && new FileInfo(current).Length > 0 && !segments.Contains(current))
            segments.Add(current);
        // not enough since the last restart: complete with what was recorded just before it
        int missing = needed - segments.Count + (segments.Contains(current) ? 1 : 0);
        if (missing > 0)
        {
            var carried = CarriedPieces(_s.ClipSeconds + 20);
            segments.InsertRange(0, carried.Skip(Math.Max(0, carried.Count - missing)));
        }
        if (segments.Count == 0) throw new InvalidOperationException(Lang.T("Rien à sauvegarder pour l'instant."));
        return Join(segments, "Clip");
    }

    /// <summary>Joins .ts pieces into an MP4 without re-encoding.</summary>
    private string Join(List<string> pieces, string prefix)
    {
        var listPath = Path.Combine(Log.Dir, $"concat_{prefix}.txt");
        File.WriteAllLines(listPath, pieces.Select(f => $"file '{f.Replace("'", "'\\''")}'"));

        Directory.CreateDirectory(_s.OutputFolder);
        string name = prefix + " " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture) + ".mp4";
        string outPath = Path.Combine(_s.OutputFolder, name);

        string args = $"-hide_banner -loglevel error -nostdin -y -f concat -safe 0 -i \"{listPath}\" " +
                      $"-map 0 -c copy -bsf:a aac_adtstoasc -metadata:s:a:0 title=\"Jeu + micro\" -metadata:s:a:1 title=Jeu -metadata:s:a:2 title=Micro -movflags +faststart \"{outPath}\"";
        var (code, err) = Ffmpeg.Run(_ffmpeg, args, 10 * 60_000);
        if (code != 0 || !File.Exists(outPath))
        {
            Log.Write($"Save failed ({code}): {err}");
            throw new IOException(Lang.T("La sauvegarde a échoué. Détails dans le journal."));
        }
        return outPath;
    }

    private sealed record Entry(string Path, double Start, double End);

    private List<Entry> ReadEntries()
    {
        for (int attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                using var fs = new FileStream(ListPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(fs);
                var list = new List<Entry>();
                foreach (var line in reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    var parts = line.Split(',');
                    if (parts.Length < 3 || !parts[0].StartsWith("buf_") || !parts[0].EndsWith(".ts")) continue;
                    if (!double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var st)) continue;
                    if (!double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var en)) continue;
                    list.Add(new Entry(Path.Combine(_bufferDir, parts[0]), st, en));
                }
                if (list.Count > 0) return list;
            }
            catch (IOException) { }
            Thread.Sleep(50); // ffmpeg may be rewriting the list right now
        }
        return new List<Entry>();
    }

    private List<string> ReadSegmentList() => ReadEntries().Select(e => e.Path).ToList();

    private string CurrentSegment(List<string> finished) => finished.Count == 0
        ? Path.Combine(_bufferDir, "buf_000.ts")
        : Path.Combine(_bufferDir, $"buf_{(SegmentIndex(finished[^1]) + 1) % _wrap:000}.ts");

    // ---------------- Free recording ----------------
    // No second capture: while recording, every finished 2-second piece of the replay buffer
    // is copied aside before it gets recycled, then everything is joined on stop.

    private sealed class Recording
    {
        public required string Dir;
        public required double StartAt;
        public required int Generation;
        public readonly HashSet<string> Copied = new();
        public int Count;
        public readonly DateTime Began = DateTime.UtcNow;
        public System.Threading.Timer? Timer;
    }

    private Recording? _rec;
    private int _generation;
    private readonly object _recGate = new();

    public bool IsRecording => _rec != null;
    public TimeSpan RecordingElapsed => _rec == null ? TimeSpan.Zero : DateTime.UtcNow - _rec.Began;

    public void StartRecording()
    {
        if (!Running) throw new InvalidOperationException(Lang.T("La capture n'est pas active."));
        if (_rec != null) return;
        var entries = ReadEntries();
        var dir = Path.Combine(Log.Dir, "recording", DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        Directory.CreateDirectory(dir);
        _rec = new Recording
        {
            Dir = dir,
            StartAt = entries.Count > 0 ? entries[^1].End - 0.01 : -1, // the segment being written now
            Generation = _generation,
        };
        _rec.Timer = new System.Threading.Timer(_ => { try { Harvest(); } catch (Exception ex) { Log.Write("Harvest: " + ex.Message); } }, null, 500, 500);
    }

    private void Harvest()
    {
        lock (_recGate)
        {
            var rec = _rec;
            if (rec == null) return;
            foreach (var e in ReadEntries())
            {
                string key = $"{_generation}|{e.Start:0.000}";
                if (rec.Copied.Contains(key)) continue;
                if (_generation == rec.Generation && e.Start < rec.StartAt) continue;
                if (!File.Exists(e.Path)) continue;
                File.Copy(e.Path, Path.Combine(rec.Dir, $"rec_{rec.Count++:00000}.ts"), true);
                rec.Copied.Add(key);
            }
        }
    }

    /// <summary>Stops the free recording and writes the MP4. Returns its path.</summary>
    public string StopRecording()
    {
        var rec = _rec ?? throw new InvalidOperationException("Aucun enregistrement en cours.");
        rec.Timer?.Dispose();
        Harvest();
        lock (_recGate)
        {
            _rec = null;
            // last, partial piece: the segment being written right now
            var current = CurrentSegment(ReadSegmentList());
            if (File.Exists(current) && new FileInfo(current).Length > 0)
                File.Copy(current, Path.Combine(rec.Dir, $"rec_{rec.Count++:00000}.ts"), true);
        }
        var pieces = Directory.GetFiles(rec.Dir, "rec_*.ts").OrderBy(f => f, StringComparer.Ordinal).ToList();
        if (pieces.Count == 0) throw new InvalidOperationException(Lang.T("L'enregistrement est vide : la capture était bloquée. Elle redémarre, réessaie dans quelques secondes."));
        string outPath = Join(pieces, "Enregistrement");
        try { Directory.Delete(rec.Dir, true); } catch { }
        return outPath;
    }

    private static int SegmentIndex(string path) =>
        int.Parse(Path.GetFileNameWithoutExtension(path).AsSpan(4), CultureInfo.InvariantCulture);

    public void Dispose()
    {
        Stop();
        _restartTimer.Dispose();
        _watchdog.Dispose();
    }
}
