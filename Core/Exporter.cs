using System.Globalization;

namespace Clipr;

/// <summary>Cutting and vertical exports (TikTok, Shorts, Reels). Always a new file: the original is kept.</summary>
public static class Exporter
{
    public enum Vertical { Crop, Blur }

    private static string F(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>Good-quality settings for a file to keep or share (not live capture).</summary>
    private static string VideoArgs(string encoder) => encoder switch
    {
        "h264_nvenc" => "-c:v h264_nvenc -preset p5 -tune hq -rc vbr -cq 21 -b:v 0 -maxrate 20M -bufsize 40M -bf 0",
        "h264_amf" => "-c:v h264_amf -usage transcoding -quality quality -rc vbr_peak -b:v 12M -maxrate 20M -bufsize 40M",
        "h264_qsv" => "-c:v h264_qsv -preset medium -global_quality 22",
        _ => "-c:v libx264 -preset veryfast -crf 20",
    };

    private static string PixFmt(string encoder) => encoder == "libx264" ? "yuv420p" : "nv12";

    /// <summary>Keeps only [start, end] of a clip, frame-accurate, every audio track kept. Returns the new file.</summary>
    public static string Trim(string ffmpeg, string encoder, string clip, double start, double end, IProgress<double>? progress = null) =>
        Run(ffmpeg, encoder, clip, Next(clip, Lang.T("coupé")), start, end, enc => $"[0:v]format={PixFmt(enc)}[v]", allAudio: true, fpsMax: false, progress);

    /// <summary>9:16 version, 1080x1920, at most 60 images/s: centre crop, or the whole picture over a blurred copy.</summary>
    public static string MakeVertical(string ffmpeg, string encoder, string clip, double start, double end, Vertical mode, IProgress<double>? progress = null) =>
        Run(ffmpeg, encoder, clip, Next(clip, Lang.T("vertical")), start, end, enc => mode == Vertical.Crop
            ? $"[0:v]crop=trunc(ih*9/16/2)*2:ih,scale=1080:1920:flags=lanczos,setsar=1,format={PixFmt(enc)}[v]"
            : "[0:v]split[a][b];[a]scale=540:960:force_original_aspect_ratio=increase,crop=540:960,boxblur=12:2,eq=brightness=-0.08,scale=1080:1920[bg];" +
              $"[b]scale=1080:-2:flags=lanczos[fg];[bg][fg]overlay=(W-w)/2:(H-h)/2,setsar=1,format={PixFmt(enc)}[v]",
            allAudio: false, fpsMax: true, progress);

    private static string Run(string ffmpeg, string encoder, string clip, string output, double start, double end,
        Func<string, string> graph, bool allAudio, bool fpsMax, IProgress<double>? progress)
    {
        double total = Math.Max(0.1, end - start);
        // ffmpeg tells how far it is ("out_time_us=…" lines on stdout)
        void OnOut(string line)
        {
            if (progress == null || !line.StartsWith("out_time_us=")) return;
            if (long.TryParse(line.AsSpan(12), out long us) && us > 0) progress.Report(Math.Clamp(us / 1e6 / total, 0, 0.99));
        }
        string cut = (start > 0.01 ? $"-ss {F(start)} " : "");
        string len = end > start ? $"-t {F(end - start)} " : "";
        // the graphics chip first, the processor if that fails (old driver, chip busy…)
        foreach (var enc in encoder is "" or "libx264" ? new[] { "libx264" } : new[] { encoder, "libx264" })
        {
            progress?.Report(0);
            string args = $"-hide_banner -loglevel error -nostdin -y -progress pipe:1 -nostats {cut}-i \"{clip}\" {len}-filter_complex \"{graph(enc)}\" -map \"[v]\" " +
                          (allAudio ? "-map 0:a? " : "-map 0:a:0? ") + (fpsMax ? "-fpsmax 60 " : "") +
                          $"{VideoArgs(enc)} -c:a aac -b:a 160k -movflags +faststart \"{output}\"";
            var (code, err) = Ffmpeg.Run(ffmpeg, args, 30 * 60_000, OnOut);
            if (code == 0 && File.Exists(output) && new FileInfo(output).Length > 0)
            {
                ClipLibrary.EnsureThumbnail(ffmpeg, output);
                return output;
            }
            Log.Write($"Export {enc} failed ({code}): {err.Trim()}");
            try { File.Delete(output); } catch { }
        }
        throw new IOException(Lang.T("L'export a échoué. Détails dans le journal."));
    }

    private static string Next(string clip, string suffix)
    {
        string dir = Path.GetDirectoryName(clip)!;
        string name = Path.GetFileNameWithoutExtension(clip);
        string path = Path.Combine(dir, $"{name} ({suffix}).mp4");
        for (int i = 2; File.Exists(path); i++) path = Path.Combine(dir, $"{name} ({suffix} {i}).mp4");
        return path;
    }
}
