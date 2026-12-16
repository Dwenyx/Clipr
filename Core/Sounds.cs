using System.Media;

namespace Clipr;

/// <summary>Only meaningful moments make a sound: a clip, a recording starting / stopping, a screenshot.</summary>
public enum Sfx { Clip, RecStart, RecStop, Shot, Done, Error }

/// <summary>
/// Interface sounds from Kenney's "Interface Sounds" and "UI Audio" packs (CC0, kenney.nl).
/// Volume is applied once by scaling the samples in memory, so playback stays a plain SoundPlayer call.
/// </summary>
public static class Sounds
{
    private static readonly Dictionary<Sfx, SoundPlayer> Cache = new();
    private static readonly object Gate = new();
    private static int _volume = 60;
    private static string _pack = "Doux";

    public static bool SaveEnabled { get; set; } = true;

    public static void Configure(Settings s)
    {
        SaveEnabled = s.PlaySound;
        lock (Gate)
        {
            if (s.SoundVolume != _volume || s.SoundPack != _pack) Cache.Clear();
            _volume = s.SoundVolume;
            _pack = s.SoundPack;
        }
    }

    public static readonly string[] Styles = { "Doux", "Clair", "Rétro" };

    private static string ResourceName(Sfx s)
    {
        string style = _pack switch { "Clair" => "clair", "Rétro" => "retro", _ => "doux" };
        return s switch
        {
            Sfx.Clip => $"Clipr.Sounds.{style}_clip.wav",
            Sfx.RecStart => $"Clipr.Sounds.{style}_rec_start.wav",
            Sfx.RecStop => $"Clipr.Sounds.{style}_rec_stop.wav",
            Sfx.Shot => $"Clipr.Sounds.{style}_shot.wav",
            Sfx.Done => "Clipr.Sounds.done.wav",
            _ => "Clipr.Sounds.error.wav",
        };
    }

    public static void Play(Sfx s)
    {
        bool allowed = s is Sfx.Done or Sfx.Error || SaveEnabled;
        if (!allowed || _volume <= 0) return;
        try
        {
            SoundPlayer? p;
            lock (Gate)
            {
                if (!Cache.TryGetValue(s, out p))
                {
                    var data = Load(ResourceName(s), _volume / 100.0);
                    if (data == null) return;
                    p = new SoundPlayer(new MemoryStream(data));
                    p.Load();
                    Cache[s] = p;
                }
            }
            p.Play();
        }
        catch (Exception ex) { Log.Write("Sound: " + ex.Message); }
    }

    /// <summary>Reads a 16-bit PCM WAV and scales it (perceptual curve).</summary>
    private static byte[]? Load(string resource, double volume)
    {
        using var stream = typeof(Sounds).Assembly.GetManifestResourceStream(resource);
        if (stream == null) return null;
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        var bytes = ms.ToArray();
        double gain = volume * volume;
        // find the "data" chunk
        int pos = 12;
        while (pos + 8 <= bytes.Length)
        {
            string id = System.Text.Encoding.ASCII.GetString(bytes, pos, 4);
            int size = BitConverter.ToInt32(bytes, pos + 4);
            if (id == "data")
            {
                int end = Math.Min(bytes.Length, pos + 8 + size);
                for (int i = pos + 8; i + 1 < end; i += 2)
                {
                    short v = BitConverter.ToInt16(bytes, i);
                    short scaled = (short)Math.Clamp(v * gain, short.MinValue, short.MaxValue);
                    bytes[i] = (byte)(scaled & 0xFF);
                    bytes[i + 1] = (byte)((scaled >> 8) & 0xFF);
                }
                break;
            }
            pos += 8 + size + (size & 1);
        }
        return bytes;
    }
}
