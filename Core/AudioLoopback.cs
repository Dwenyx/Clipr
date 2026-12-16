using System.Collections.Concurrent;
using System.IO.Pipes;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Clipr;

/// <summary>
/// Captures what the PC plays (WASAPI loopback) and streams raw samples to ffmpeg through a named pipe.
/// A silent output stream keeps loopback ticking when nothing plays, so audio and video stay in sync.
/// </summary>
public sealed class AudioLoopback : IDisposable
{
    private readonly WasapiLoopbackCapture _capture;
    private readonly WasapiOut _silence;
    private readonly NamedPipeServerStream _pipe;
    private readonly BlockingCollection<byte[]> _queue = new(boundedCapacity: 512);
    private readonly Thread _writer;
    private volatile bool _connected;

    public string PipePath { get; }
    /// <summary>ffmpeg input options describing the raw stream, e.g. "-f f32le -ar 48000 -ac 2".</summary>
    public string FfmpegInputFormat { get; }

    public AudioLoopback()
    {
        string name = $"clipr_audio_{Environment.ProcessId}_{Environment.TickCount64}";
        PipePath = $@"\\.\pipe\{name}";
        _pipe = new NamedPipeServerStream(name, PipeDirection.Out, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous, 0, 1 << 20);

        _capture = new WasapiLoopbackCapture();
        var wf = _capture.WaveFormat;
        bool isFloat = wf.Encoding == WaveFormatEncoding.IeeeFloat ||
                       (wf is WaveFormatExtensible ext && ext.SubFormat == NAudio.Dmo.AudioMediaSubtypes.MEDIASUBTYPE_IEEE_FLOAT);
        string fmt = isFloat ? "f32le" : wf.BitsPerSample switch { 16 => "s16le", 24 => "s24le", _ => "s32le" };
        FfmpegInputFormat = $"-f {fmt} -ar {wf.SampleRate} -ac {wf.Channels}";

        _capture.DataAvailable += (_, e) =>
        {
            if (!_connected || e.BytesRecorded == 0) return;
            var chunk = new byte[e.BytesRecorded];
            Buffer.BlockCopy(e.Buffer, 0, chunk, 0, e.BytesRecorded);
            try { _queue.TryAdd(chunk); } // drop rather than block the audio thread if ffmpeg stalls
            catch (InvalidOperationException) { } // already disposed
        };

        _silence = new WasapiOut(AudioClientShareMode.Shared, 200);
        _silence.Init(new SilenceProvider(WaveFormat.CreateIeeeFloatWaveFormat(wf.SampleRate, wf.Channels)));

        _writer = new Thread(WriteLoop) { IsBackground = true, Name = "Clipr audio pipe" };
    }

    /// <summary>Call before launching ffmpeg; data flows once ffmpeg opens the pipe.</summary>
    public void Start()
    {
        _silence.Play();
        _capture.StartRecording();
        _writer.Start();
    }

    private void WriteLoop()
    {
        try
        {
            _pipe.WaitForConnection();
            _connected = true;
            foreach (var chunk in _queue.GetConsumingEnumerable())
                _pipe.Write(chunk, 0, chunk.Length);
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
        _queue.CompleteAdding();
        try { _capture.StopRecording(); } catch { }
        try { _silence.Stop(); } catch { }
        _capture.Dispose();
        _silence.Dispose();
        try { _pipe.Dispose(); } catch { }
    }
}
