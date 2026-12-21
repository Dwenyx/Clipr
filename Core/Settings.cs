using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace Clipr;

public enum Quality { Faible, Moyenne, Haute }

public sealed class Settings
{
    public int ClipSeconds { get; set; } = 30;
    public int Fps { get; set; } = 60;
    public Quality Quality { get; set; } = Quality.Moyenne;
    public int MonitorIndex { get; set; } = 0;
    public bool RecordSystemAudio { get; set; } = true;
    /// <summary>Audio output whose sound is recorded ("" = Windows default).</summary>
    public string OutputDevice { get; set; } = "";
    public int SystemVolume { get; set; } = 100;
    public bool RecordMic { get; set; }
    /// <summary>Microphone ("" = Windows default).</summary>
    public string MicDevice { get; set; } = "";
    public int MicVolume { get; set; } = 100;
    /// <summary>With the mic on: game and mic also on their own audio tracks (the first track stays the mix).</summary>
    public bool SeparateTracks { get; set; } = true;
    public Keys Hotkey { get; set; } = Keys.Alt | Keys.F10;
    public string OutputFolder { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Clipr");
    public bool PlaySound { get; set; } = true;
    public bool UiSounds { get; set; } = true;
    public bool ShowOverlay { get; set; } = true;
    public bool CloseHintShown { get; set; }
    public Keys RecordHotkey { get; set; } = Keys.Alt | Keys.F9;
    public Keys ShotHotkey { get; set; } = Keys.Alt | Keys.F8;
    public string AccentHex { get; set; } = "#EF4444";
    /// <summary>2 = red is the default color (0.5.0).</summary>
    public int SettingsVersion { get; set; }
    public string Theme { get; set; } = "Noir";
    public string SoundPack { get; set; } = "Doux";
    public int SoundVolume { get; set; } = 60;
    public bool Animations { get; set; } = true;
    /// <summary>Clips and captures go in a folder named after the game being played.</summary>
    public bool SortByGame { get; set; } = true;
    /// <summary>"" = like Windows, "fr" or "en".</summary>
    public string Language { get; set; } = "";
    /// <summary>Encoder found by auto-detection (h264_nvenc, h264_amf, h264_qsv or libx264). Empty = not detected yet.</summary>
    public string Encoder { get; set; } = "";
    /// <summary>"dda" (GPU capture) or "gdi" (plain desktop copy, fallback). Found with the encoder.</summary>
    public string CaptureApi { get; set; } = "dda";

    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Clipr", "settings.json");

    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath), JsonOpts) ?? new Settings();
                if (s.SettingsVersion < 2)
                {
                    // violet was the old default: move to the new red default, keep any other choice
                    if (string.Equals(s.AccentHex, "#8B5CF6", StringComparison.OrdinalIgnoreCase)) s.AccentHex = "#EF4444";
                    s.SettingsVersion = 2;
                    try { s.Save(); } catch { }
                }
                if (s.Fps is not (30 or 60 or 120 or 144)) s.Fps = 60;
                return s;
            }
        }
        catch (Exception ex) { Log.Write("Settings load failed: " + ex.Message); }
        return new Settings { SettingsVersion = 2 };
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, JsonOpts));
    }

    public Settings Clone() => JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(this, JsonOpts), JsonOpts)!;

    /// <summary>True when a change requires restarting the capture process.</summary>
    public bool CaptureDiffers(Settings o) =>
        ReplayBuffer.CapacitySeconds(ClipSeconds) != ReplayBuffer.CapacitySeconds(o.ClipSeconds) || Fps != o.Fps || Quality != o.Quality ||
        MonitorIndex != o.MonitorIndex || RecordSystemAudio != o.RecordSystemAudio || Encoder != o.Encoder || CaptureApi != o.CaptureApi ||
        RecordMic != o.RecordMic || MicDevice != o.MicDevice || OutputDevice != o.OutputDevice || SeparateTracks != o.SeparateTracks;

    public bool HasAudio => RecordSystemAudio || RecordMic;

    /// <summary>True when old and new pieces can't be joined into one video (size, frame rate, streams…).</summary>
    public bool FormatDiffers(Settings o) =>
        Fps != o.Fps || Quality != o.Quality || MonitorIndex != o.MonitorIndex || HasAudio != o.HasAudio || OutputDevice != o.OutputDevice || Encoder != o.Encoder ||
        RecordMic != o.RecordMic || SeparateTracks != o.SeparateTracks;

    // ---- Start with Windows (per-user, no admin rights) ----
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static bool StartWithWindows
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue("Clipr") is string;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue("Clipr", $"\"{Environment.ProcessPath}\" --tray");
            else key.DeleteValue("Clipr", false);
        }
    }

    public static string HotkeyToText(Keys k)
    {
        var parts = new List<string>();
        if (k.HasFlag(Keys.Control)) parts.Add("Ctrl");
        if (k.HasFlag(Keys.Alt)) parts.Add("Alt");
        if (k.HasFlag(Keys.Shift)) parts.Add("Maj");
        var code = k & Keys.KeyCode;
        if (code != Keys.None) parts.Add(KeyName(code));
        return string.Join(" + ", parts);
    }

    private static string KeyName(Keys code) => code switch
    {
        >= Keys.D0 and <= Keys.D9 => ((int)(code - Keys.D0)).ToString(),
        >= Keys.NumPad0 and <= Keys.NumPad9 => "Pavé " + (int)(code - Keys.NumPad0),
        Keys.Space => "Espace",
        Keys.PrintScreen => "Impr. écran",
        Keys.Insert => "Inser",
        Keys.Delete => "Suppr",
        Keys.Home => "Début",
        Keys.End => "Fin",
        Keys.PageUp => "Page préc.",
        Keys.PageDown => "Page suiv.",
        Keys.Pause => "Pause",
        Keys.Scroll => "Arrêt défil",
        _ => code.ToString(),
    };
}
