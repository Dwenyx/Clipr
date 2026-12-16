using System.Media;

namespace Clipr;

public enum Sfx { Click, ToggleOn, ToggleOff, Saved, Start, Pause, RecStart, RecStop, Done, Error }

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

    public static bool UiEnabled { get; set; } = true;
    public static bool SaveEnabled { get; set; } = true;

    public static void Configure(Settings s)
    {
        UiEnabled = s.UiSounds;
        SaveEnabled = s.PlaySound;
        lock (Gate)
        {
            if (s.SoundVolume != _volume || s.SoundPack != _pack) Cache.Clear();
            _volume = s.SoundVolume;
            _pack = s.SoundPack;
        }
    }

    private static string ResourceName(Sfx s)
    {
        string name = s switch
        {
            Sfx.Click => "click", Sfx.ToggleOn => "toggle_on", Sfx.ToggleOff => "toggle_off",
            Sfx.Saved => "saved", Sfx.Start => "start", Sfx.Pause => "pause",
            Sfx.RecStart => "rec_start", Sfx.RecStop => "rec_stop", Sfx.Done => "done", _ => "error",
        };
        bool mechanical = _pack == "Mécanique" && s is Sfx.Click or Sfx.ToggleOn or Sfx.ToggleOff;
        return $"Clipr.Sounds.{(mechanical ? "mech_" : "")}{name}.wav";
    }

    public static void Play(Sfx s)
    {
        bool allowed = s switch
        {
            Sfx.Saved or Sfx.RecStop => SaveEnabled,
            Sfx.Done => true,
            _ => UiEnabled,
        };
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
