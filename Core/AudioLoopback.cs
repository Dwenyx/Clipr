using System.IO.Pipes;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Clipr;

/// <summary>
/// Captures what the PC plays (WASAPI loopback) and, if wanted, a microphone, mixes both here and streams
/// one float stereo track to ffmpeg through a named pipe. The PC output is the clock: a silent output stream
/// keeps it ticking when nothing plays, so audio and video stay in sync; the mic is resampled to match it.
/// Volumes are read live, so moving a slider needs no restart.
/// </summary>
public sealed class AudioLoopback : IDisposable
{
    /// <summary>Live gains (1 = 100 %).</summary>
    public static volatile float SystemGain = 1f, MicGain = 1f;

    private readonly WasapiLoopbackCapture _capture;
    private readonly WasapiOut _silence;
    private readonly WasapiCapture? _mic;
    private readonly BufferedWaveProvider? _micBuffer;
    private readonly ISampleProvider? _micSamples;
    private readonly bool _system;
    private readonly WaveFormat _in;
    private readonly int _channels; // of the PC output (2, but 1 or 6/8 on some PCs)
    private readonly int _outCh;    // sent to ffmpeg: 2 (mix) or 6 (mix, PC alone, mic alone)
    /// <summary>True when the stream carries three stereo tracks: mix, PC sound, microphone.</summary>
    public bool Split { get; }
    private readonly NamedPipeServerStream _pipe;
    private readonly Thread _writer;
    // mixed samples waiting for the writer (about 2 s of room)
    private readonly float[] _ring;
    private int _ringRead, _ringCount;
    private readonly object _ringGate = new();
    private volatile bool _connected;
    private float[] _mix = Array.Empty<float>(), _micRead = Array.Empty<float>(), _dev = Array.Empty<float>();

    public string PipePath { get; }
    /// <summary>ffmpeg input options describing the raw stream, e.g. "-f f32le -ar 48000 -ac 2".</summary>
    public string FfmpegInputFormat { get; }

    public AudioLoopback(string outputDevice = "", bool system = true, string? micDevice = null, bool split = false)
    {
        _system = system;
        string name = $"clipr_audio_{Environment.ProcessId}_{Environment.TickCount64}";
        PipePath = $@"\\.\pipe\{name}";
        _pipe = new NamedPipeServerStream(name, PipeDirection.Out, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous, 0, 1 << 20);

        var output = AudioDevices.Find(outputDevice, DataFlow.Render);
        _capture = new WasapiLoopbackCapture(output);
        _in = _capture.WaveFormat;
        _channels = _in.Channels;
        Split = split && system && micDevice != null;
        _outCh = Split ? 6 : 2;
        FfmpegInputFormat = $"-f f32le -ar {_in.SampleRate} -ac {_outCh}";
        _ring = new float[_in.SampleRate * _outCh * 2];

        if (micDevice != null)
        {
            try
            {
                _mic = new WasapiCapture(AudioDevices.Find(micDevice, DataFlow.Capture), true, 20);
                _micBuffer = new BufferedWaveProvider(_mic.WaveFormat) { DiscardOnBufferOverflow = true, BufferDuration = TimeSpan.FromSeconds(1), ReadFully = true };
                ISampleProvider sp = _micBuffer.ToSampleProvider();
                // always stereo here, whatever the mic gives (mono headsets, 4-channel laptop arrays…)
                if (sp.WaveFormat.Channels == 1) sp = new MonoToStereoSampleProvider(sp);
                else if (sp.WaveFormat.Channels > 2) sp = new MultiplexingSampleProvider(new[] { sp }, 2);
                if (sp.WaveFormat.SampleRate != _in.SampleRate) sp = new WdlResamplingSampleProvider(sp, _in.SampleRate);
                _micSamples = sp;
                _mic.DataAvailable += (_, e) =>
                {
                    if (e.BytesRecorded == 0) return;
                    // never let the mic drift behind the picture
                    if (_micBuffer.BufferedDuration > TimeSpan.FromMilliseconds(300)) _micBuffer.ClearBuffer();
                    _micBuffer.AddSamples(e.Buffer, 0, e.BytesRecorded);
                };
            }
            catch (Exception ex)
            {
                Log.Write("Micro indisponible: " + ex.Message);
                _mic?.Dispose();
                _mic = null; _micBuffer = null; _micSamples = null;
            }
        }

        _capture.DataAvailable += (_, e) =>
        {
            if (!_connected || e.BytesRecorded == 0) return;
            int n = Mix(e.Buffer, e.BytesRecorded);
            lock (_ringGate)
            {
                for (int i = 0; i < n; i++)
                {
                    if (_ringCount == _ring.Length) { _ringRead = (_ringRead + 1) % _ring.Length; _ringCount--; } // full: drop oldest
                    _ring[(_ringRead + _ringCount) % _ring.Length] = _mix[i];
                    _ringCount++;
                }
            }
        };

        _silence = new WasapiOut(output, AudioClientShareMode.Shared, false, 200);
        _silence.Init(new SilenceProvider(WaveFormat.CreateIeeeFloatWaveFormat(_in.SampleRate, _channels)));

        _writer = new Thread(WriteLoop) { IsBackground = true, Name = "Clipr audio pipe" };
    }

    /// <summary>
    /// PC sound × gain + mic × gain, as float stereo samples (surround and mono outputs are folded to stereo).
    /// When split, each frame also carries the PC sound alone and the mic alone, for editing.
    /// </summary>
    private int Mix(byte[] buffer, int bytes)
    {
        int frames = bytes / _in.BlockAlign;
        int devN = frames * _channels;
        if (_dev.Length < devN) _dev = new float[devN];
        if (_micRead.Length < frames * 2) _micRead = new float[frames * 2];
        if (_mix.Length < frames * _outCh) _mix = new float[frames * _outCh];
        float sg = _system ? SystemGain : 0f;
        if (sg > 0) AudioDevices.ToFloat(_in, buffer, bytes, _dev, 1f);
        int got = 0;
        if (_micSamples != null) got = _micSamples.Read(_micRead, 0, frames * 2);
        float mg = MicGain;
        int c = _channels;
        for (int f = 0; f < frames; f++)
        {
            float l = 0, r = 0;
            if (sg > 0)
            {
                int b = f * c;
                if (c == 1) { l = r = _dev[b]; }
                else
                {
                    l = _dev[b]; r = _dev[b + 1];
                    if (c > 2) { l += 0.707f * _dev[b + 2]; r += 0.707f * _dev[b + 2]; } // center
                    for (int k = 4; k < c; k++) { if (k % 2 == 0) l += 0.707f * _dev[b + k]; else r += 0.707f * _dev[b + k]; } // rear / side
                }
                l *= sg; r *= sg;
            }
            float ml = 0, mr = 0;
            if (f * 2 + 1 < got) { ml = _micRead[f * 2] * mg; mr = _micRead[f * 2 + 1] * mg; }
            int o = f * _outCh;
            _mix[o] = Math.Clamp(l + ml, -1f, 1f);
            _mix[o + 1] = Math.Clamp(r + mr, -1f, 1f);
            if (Split)
            {
                _mix[o + 2] = Math.Clamp(l, -1f, 1f); _mix[o + 3] = Math.Clamp(r, -1f, 1f);
                _mix[o + 4] = Math.Clamp(ml, -1f, 1f); _mix[o + 5] = Math.Clamp(mr, -1f, 1f);
            }
        }
        return frames * _outCh;
    }

    /// <summary>Call before launching ffmpeg; data flows once ffmpeg opens the pipe.</summary>
    public void Start()
    {
        _silence.Play();
        _capture.StartRecording();
        try { _mic?.StartRecording(); } catch (Exception ex) { Log.Write("Micro: " + ex.Message); }
        _writer.Start();
    }

    /// <summary>
    /// Feeds ffmpeg on a steady clock: if Windows stops delivering sound for a moment (device switched,
    /// driver hiccup, headset unplugged), silence is sent instead, so ffmpeg never waits for audio. Waiting
    /// on audio made the video stutter (duplicated frames) and could stop the recording altogether.
    /// </summary>
    private void WriteLoop()
    {
        try
        {
            _pipe.WaitForConnection();
            _connected = true;
            int rate = _in.SampleRate, ch = _outCh;
            long lag = rate / 20; // stay 50 ms behind the capture to absorb its jitter
            var clock = System.Diagnostics.Stopwatch.StartNew();
            long sent = 0; // frames
            var frame = new float[rate * ch / 2];
            var bytes = new byte[frame.Length * 4];
            while (_disposed == 0)
            {
                Thread.Sleep(10);
                long due = (long)(clock.Elapsed.TotalSeconds * rate) - lag - sent;
                while (due > 0 && _disposed == 0)
                {
                    int frames = (int)Math.Min(due, frame.Length / ch);
                    int n = frames * ch, got;
                    lock (_ringGate)
                    {
                        // too far ahead (capture burst): skip the excess to keep in sync
                        int maxKeep = (int)(rate * ch * 0.25) + n;
                        if (_ringCount > maxKeep) { int drop = _ringCount - maxKeep; _ringRead = (_ringRead + drop) % _ring.Length; _ringCount -= drop; }
                        got = Math.Min(n, _ringCount - _ringCount % ch);
                        for (int i = 0; i < got; i++) frame[i] = _ring[(_ringRead + i) % _ring.Length];
                        _ringRead = (_ringRead + got) % _ring.Length;
                        _ringCount -= got;
                    }
                    if (got < n) Array.Clear(frame, got, n - got);
                    Buffer.BlockCopy(frame, 0, bytes, 0, n * 4);
                    _pipe.Write(bytes, 0, n * 4);
                    sent += frames;
                    due -= frames;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
        {
            // ffmpeg closed the pipe (stopped or restarted): nothing to do.
        }
    }

    private int _disposed;

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1) return;
        _connected = false;
        try { _capture.StopRecording(); } catch { }
        try { _mic?.StopRecording(); } catch { }
        try { _silence.Stop(); } catch { }
        _capture.Dispose();
        _mic?.Dispose();
        _silence.Dispose();
        try { _pipe.Dispose(); } catch { }
    }
}

/// <summary>Audio devices and small helpers shared by the recorder and the level meters.</summary>
public static class AudioDevices
{
    public sealed record Device(string Id, string Name);

    /// <summary>"" = the Windows default device.</summary>
    public static MMDevice Find(string id, DataFlow flow)
    {
        using var en = new MMDeviceEnumerator();
        if (!string.IsNullOrEmpty(id))
        {
            try
            {
                var d = en.GetDevice(id);
                if (d.State == DeviceState.Active) return d;
            }
            catch { }
        }
        return en.GetDefaultAudioEndpoint(flow, Role.Multimedia);
    }

    public static List<Device> List(DataFlow flow)
    {
        try
        {
            using var en = new MMDeviceEnumerator();
            return en.EnumerateAudioEndPoints(flow, DeviceState.Active).Select(d => new Device(d.ID, d.FriendlyName)).ToList();
        }
        catch (Exception ex) { Log.Write("Audio devices: " + ex.Message); return new List<Device>(); }
    }

    public static string DefaultName(DataFlow flow)
    {
        try { using var en = new MMDeviceEnumerator(); return en.GetDefaultAudioEndpoint(flow, Role.Multimedia).FriendlyName; }
        catch { return "aucun"; }
    }

    /// <summary>Converts a raw WASAPI buffer to floats (times gain).</summary>
    public static void ToFloat(WaveFormat wf, byte[] buf, int bytes, float[] dst, float gain)
    {
        bool isFloat = wf.Encoding == WaveFormatEncoding.IeeeFloat ||
                       (wf is WaveFormatExtensible ext && ext.SubFormat == NAudio.Dmo.AudioMediaSubtypes.MEDIASUBTYPE_IEEE_FLOAT);
        if (isFloat)
        {
            int n = bytes / 4;
            Buffer.BlockCopy(buf, 0, dst, 0, n * 4);
            if (gain != 1f) for (int i = 0; i < n; i++) dst[i] *= gain;
            return;
        }
        switch (wf.BitsPerSample)
        {
            case 16:
                for (int i = 0, j = 0; j + 1 < bytes; i++, j += 2) dst[i] = BitConverter.ToInt16(buf, j) / 32768f * gain;
                break;
            case 24:
                for (int i = 0, j = 0; j + 2 < bytes; i++, j += 3) dst[i] = ((buf[j] << 8 | buf[j + 1] << 16 | buf[j + 2] << 24) >> 8) / 8388608f * gain;
                break;
            default:
                for (int i = 0, j = 0; j + 3 < bytes; i++, j += 4) dst[i] = BitConverter.ToInt32(buf, j) / 2147483648f * gain;
                break;
        }
    }
}

/// <summary>Live level of a device for the settings bars (0..1, peak). Nothing is recorded.</summary>
public sealed class AudioMeter : IDisposable
{
    private readonly MMDevice? _render;
    private readonly WasapiCapture? _capture;
    private volatile float _peak;

    public AudioMeter(string id, DataFlow flow)
    {
        try
        {
            if (flow == DataFlow.Render)
            {
                _render = AudioDevices.Find(id, flow); // the endpoint meter already knows what is playing
                return;
            }
            _capture = new WasapiCapture(AudioDevices.Find(id, flow), true, 30);
            var wf = _capture.WaveFormat;
            var tmp = Array.Empty<float>();
            _capture.DataAvailable += (_, e) =>
            {
                int n = e.BytesRecorded / Math.Max(1, wf.BitsPerSample / 8);
                if (tmp.Length < n) tmp = new float[n];
                AudioDevices.ToFloat(wf, e.Buffer, e.BytesRecorded, tmp, 1f);
                float p = 0;
                for (int i = 0; i < n; i++) { float a = Math.Abs(tmp[i]); if (a > p) p = a; }
                if (p > _peak) _peak = p;
            };
            _capture.StartRecording();
        }
        catch (Exception ex) { Log.Write("Meter: " + ex.Message); }
    }

    /// <summary>Highest level since the last call.</summary>
    public float TakePeak()
    {
        if (_render != null)
        {
            try { return _render.AudioMeterInformation.MasterPeakValue; } catch { return 0; }
        }
        float p = _peak;
        _peak = 0;
        return p;
    }

    public void Dispose()
    {
        try { _capture?.StopRecording(); } catch { }
        _capture?.Dispose();
        _render?.Dispose();
    }
}
