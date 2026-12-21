using System.IO.Compression;
using System.Net.Http;
using System.Text;

namespace Clipr;

/// <summary>Finds ffmpeg.exe (next to Clipr, in its data folder, or on PATH) and downloads it on first run.</summary>
public static class Ffmpeg
{
    private const string DownloadUrl =
        "https://github.com/BtbN/FFmpeg-Builds/releases/download/latest/ffmpeg-n8.1-latest-win64-gpl-8.1.zip";

    private static string LocalCopy => Path.Combine(Log.Dir, "ffmpeg", "ffmpeg.exe");

    public static string? Find()
    {
        var beside = Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe");
        if (File.Exists(beside)) return beside;
        if (File.Exists(LocalCopy)) return LocalCopy;
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
        {
            try
            {
                var p = Path.Combine(dir.Trim(), "ffmpeg.exe");
                if (dir.Length > 0 && File.Exists(p)) return p;
            }
            catch { }
        }
        return null;
    }

    /// <summary>Downloads the BtbN Windows build and keeps only ffmpeg.exe.</summary>
    public static async Task<string> DownloadAsync(IProgress<(long done, long total)>? progress, CancellationToken ct)
    {
        var dir = Path.GetDirectoryName(LocalCopy)!;
        Directory.CreateDirectory(dir);
        var zipPath = Path.Combine(dir, "download.zip");

        using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) })
        using (var resp = await http.GetAsync(DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            resp.EnsureSuccessStatusCode();
            long total = resp.Content.Headers.ContentLength ?? -1;
            await using var src = await resp.Content.ReadAsStreamAsync(ct);
            await using var dst = File.Create(zipPath);
            var buf = new byte[1 << 16];
            long done = 0; int read;
            var sw = Stopwatch.StartNew();
            while ((read = await src.ReadAsync(buf, ct)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, read), ct);
                done += read;
                if (sw.ElapsedMilliseconds > 100) { sw.Restart(); progress?.Report((done, total)); }
            }
            progress?.Report((done, total));
        }

        await Task.Run(() => Extract(zipPath), ct);
        return LocalCopy;
    }

    private static void Extract(string zipPath)
    {
        using (var zip = ZipFile.OpenRead(zipPath))
        {
            var entry = zip.Entries.FirstOrDefault(e =>
                e.FullName.EndsWith("/bin/ffmpeg.exe", StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidDataException("ffmpeg.exe introuvable dans l'archive téléchargée.");
            entry.ExtractToFile(LocalCopy, overwrite: true);
        }
        File.Delete(zipPath);
    }

    public static bool IsInstalledLocally => File.Exists(LocalCopy);

    /// <summary>Runs ffmpeg to completion and returns (exit code, stderr).</summary>
    public static (int code, string err) Run(string exe, string args, int timeoutMs, Action<string>? onOutput = null)
    {
        var psi = new ProcessStartInfo(exe, args)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            RedirectStandardInput = true,
        };
        using var p = Process.Start(psi)!;
        Job.Add(p);
        var err = new StringBuilder();
        p.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (err) err.AppendLine(e.Data); };
        p.OutputDataReceived += (_, e) => { if (e.Data != null) onOutput?.Invoke(e.Data); };
        p.BeginErrorReadLine();
        p.BeginOutputReadLine();
        if (!p.WaitForExit(timeoutMs))
        {
            try { p.Kill(true); } catch { }
            return (-1, "timeout");
        }
        p.WaitForExit();
        lock (err) return (p.ExitCode, err.ToString());
    }

    /// <summary>Writes a small JPEG preview and returns the clip duration in seconds (or 0).</summary>
    public static double MakeThumbnail(string exe, string clip, string jpg)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(jpg)!);
        var (_, err) = Run(exe, $"-hide_banner -nostdin -y -ss 1 -i \"{clip}\" -frames:v 1 -vf scale=384:-2 -q:v 4 \"{jpg}\"", 20000);
        var m = System.Text.RegularExpressions.Regex.Match(err, @"Duration: (\d+):(\d+):(\d+(?:\.\d+)?)");
        if (!m.Success) return 0;
        return int.Parse(m.Groups[1].Value) * 3600 + int.Parse(m.Groups[2].Value) * 60 +
               double.Parse(m.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>One still frame of the monitor (Desktop Duplication, works with games) saved as PNG.</summary>
    public static bool Screenshot(string exe, int monitor, string png)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(png)!);
        var o = Displays.Locate(monitor);
        string dev = o != null && o.Adapter != 0 ? $"-init_hw_device d3d11va=dda:{o.Adapter} -filter_hw_device dda " : "";
        var (code, err) = Run(exe, $"-hide_banner -loglevel error -nostdin -y {dev}" +
            $"-filter_complex \"ddagrab=output_idx={o?.Index ?? monitor}:framerate=30:draw_mouse=0,hwdownload,format=bgra,format=rgb24[v]\" " +
            $"-map \"[v]\" -frames:v 1 -c:v png -compression_level 3 \"{png}\"", 8000);
        if (code != 0) Log.Write($"Screenshot ffmpeg: exit {code} {err.Trim()}");
        return code == 0 && File.Exists(png) && new FileInfo(png).Length > 0;
    }

    // ---------------- Encoders ----------------

    /// <summary>Hardware encoders first: they keep CPU usage close to zero.</summary>
    public static readonly string[] EncoderPriority = { "h264_nvenc", "h264_amf", "h264_qsv", "libx264" };

    public static string FriendlyName(string encoder) => encoder switch
    {
        "h264_nvenc" => "NVIDIA (NVENC)",
        "h264_amf" => "AMD (AMF)",
        "h264_qsv" => "Intel (Quick Sync)",
        "libx264" => Lang.T("Processeur (x264, plus gourmand)"),
        _ => Lang.T("non détecté"),
    };

    /// <summary>Filter chain that turns ddagrab's GPU frames into what the encoder accepts.</summary>
    public static string PrepFilter(string encoder) => encoder switch
    {
        "h264_qsv" => "hwmap=derive_device=qsv,format=qsv",
        "libx264" => "hwdownload,format=bgra,format=yuv420p",
        _ => "null", // NVENC and AMF take D3D11 frames directly: no copy to system memory.
    };

    /// <summary>
    /// Variable bitrate driven by quality: calm scenes (menus, desktop) take far less space than action,
    /// which still gets up to maxK. cq is the quality target (lower = sharper, bigger).
    /// </summary>
    public static string EncoderArgs(string encoder, int targetK, int maxK, int cq, int gop)
    {
        string gopArgs = $"-g {gop} -bf 0";
        string cap = $"-maxrate {maxK}k -bufsize {maxK * 2}k";
        return encoder switch
        {
            "h264_nvenc" => $"-c:v h264_nvenc -preset p4 -tune hq -rc vbr -cq {cq} -b:v 0 {cap} -spatial-aq 1 -forced-idr 1 {gopArgs}",
            "h264_amf" => $"-c:v h264_amf -usage transcoding -quality balanced -rc vbr_peak -b:v {targetK}k {cap} {gopArgs}",
            "h264_qsv" => $"-c:v h264_qsv -preset veryfast -b:v {targetK}k {cap} {gopArgs}",
            _ => $"-c:v libx264 -preset ultrafast -tune zerolatency -crf {cq + 2} {cap} {gopArgs}",
        };
    }

    // ---------------- Capture source ----------------

    /// <summary>
    /// The video source for a screen. "dda" = Desktop Duplication on the GPU (fast, works with games), on the
    /// graphics chip the screen is plugged into. "gdi" = plain desktop copy, the fallback for PCs where the GPU
    /// path fails (remote desktop, odd drivers, some laptops). Returns input arguments and the filter
    /// chain that ends in [v]. inputIndex = number of inputs placed before it (the audio pipe).
    /// </summary>
    public static (string inputs, string graph) VideoSource(string api, int monitor, int fps, bool mouse, string encoder, int inputIndex)
    {
        var o = Displays.Locate(monitor);
        if (api == "gdi")
        {
            string area = o != null ? $"-offset_x {o.X} -offset_y {o.Y} -video_size {o.Width - o.Width % 2}x{o.Height - o.Height % 2} " : "";
            string fmt = encoder == "libx264" ? "yuv420p" : "nv12";
            return ($"-f gdigrab -framerate {fps} -draw_mouse {(mouse ? 1 : 0)} {area}-i desktop ", $"[{inputIndex}:v]format={fmt}[v]");
        }
        int adapter = o?.Adapter ?? 0, output = o?.Index ?? monitor;
        string dev = adapter != 0 ? $"-init_hw_device d3d11va=dda:{adapter} -filter_hw_device dda " : "";
        return (dev, $"ddagrab=output_idx={output}:framerate={fps}:draw_mouse={(mouse ? 1 : 0)},{PrepFilter(encoder)}[v]");
    }

    /// <summary>
    /// Tries the real capture path with each encoder, GPU capture first, then the plain desktop copy.
    /// Returns (capture api, encoder), or ("", "") when nothing works.
    /// </summary>
    public static (string api, string encoder) DetectEncoder(string exe, int monitor)
    {
        Displays.LogAll();
        foreach (var api in new[] { "dda", "gdi" })
            foreach (var enc in EncoderPriority)
            {
                var (inputs, graph) = VideoSource(api, monitor, 30, false, enc, 0);
                string args = $"-hide_banner -loglevel error -nostdin {inputs}-filter_complex \"{graph}\" -map \"[v]\" " +
                              $"-frames:v 10 {EncoderArgs(enc, 4000, 6000, 25, 60)} -f null -";
                var (code, err) = Run(exe, args, 15000);
                Log.Write($"Encoder test {api}/{enc}: exit {code} {err.Trim()}");
                if (code == 0) return (api, enc);
            }
        return ("", "");
    }
}
