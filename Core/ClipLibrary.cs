using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Media.Imaging;

namespace Clipr;

public sealed class ClipItem : INotifyPropertyChanged
{
    public ClipItem(FileInfo f)
    {
        Path = f.FullName;
        Created = f.LastWriteTime;
        SizeBytes = f.Length;
    }

    public string Path { get; }
    /// <summary>Free recordings are saved as "Enregistrement …", replay clips as "Clip …".</summary>
    public bool IsRecording => System.IO.Path.GetFileName(Path).StartsWith("Enregistrement", StringComparison.OrdinalIgnoreCase);
    public DateTime Created { get; }
    public long SizeBytes { get; }

    public string Title => Created.Date == DateTime.Today
        ? "Aujourd'hui, " + Created.ToString("HH:mm", CultureInfo.InvariantCulture)
        : Created.Date == DateTime.Today.AddDays(-1)
            ? "Hier, " + Created.ToString("HH:mm", CultureInfo.InvariantCulture)
            : Created.ToString("d MMM, HH:mm", new CultureInfo("fr-FR", false));

    public string SizeText => SizeBytes >= 1 << 30 ? $"{SizeBytes / (double)(1 << 30):0.0} Go" : $"{SizeBytes / (double)(1 << 20):0} Mo";

    private BitmapImage? _thumb;
    public BitmapImage? Thumb { get => _thumb; set { _thumb = value; Changed(); } }

    private string _duration = "";
    public string Duration { get => _duration; set { _duration = value; Changed(); } }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Changed([CallerMemberName] string? n = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}

/// <summary>Lists clips and keeps small cached previews in %LOCALAPPDATA%\Clipr\thumbs.</summary>
public static class ClipLibrary
{
    private static readonly string ThumbDir = System.IO.Path.Combine(Log.Dir, "thumbs");
    private static readonly SemaphoreSlim OneAtATime = new(1);

    public static List<ClipItem> List(string folder)
    {
        if (!Directory.Exists(folder)) return new List<ClipItem>();
        return new DirectoryInfo(folder).GetFiles("*.mp4")
            .OrderByDescending(f => f.LastWriteTime)
            .Select(f => new ClipItem(f))
            .ToList();
    }

    private static string Key(string clip)
    {
        var fi = new FileInfo(clip);
        return System.IO.Path.Combine(ThumbDir, $"{System.IO.Path.GetFileNameWithoutExtension(clip)}_{fi.Length}");
    }

    public static void EnsureThumbnail(string ffmpeg, string clip)
    {
        string key = Key(clip);
        if (File.Exists(key + ".jpg") && File.Exists(key + ".txt")) return;
        double seconds = Ffmpeg.MakeThumbnail(ffmpeg, clip, key + ".jpg");
        File.WriteAllText(key + ".txt", seconds.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Loads preview and duration in the background, generating them if needed (one ffmpeg at a time).</summary>
    public static async Task LoadAsync(ClipItem item, string? ffmpeg)
    {
        string key = Key(item.Path);
        await OneAtATime.WaitAsync();
        try
        {
            if (ffmpeg != null && !File.Exists(key + ".jpg"))
                await Task.Run(() => EnsureThumbnail(ffmpeg, item.Path));
        }
        catch (Exception ex) { Log.Write("Thumbnail: " + ex.Message); }
        finally { OneAtATime.Release(); }

        if (File.Exists(key + ".jpg"))
        {
            var bmp = await Task.Run(() =>
            {
                var b = new BitmapImage();
                b.BeginInit();
                b.CacheOption = BitmapCacheOption.OnLoad;
                b.DecodePixelWidth = 384;
                b.UriSource = new Uri(key + ".jpg");
                b.EndInit();
                b.Freeze();
                return b;
            });
            item.Thumb = bmp;
        }
        if (File.Exists(key + ".txt") &&
            double.TryParse(File.ReadAllText(key + ".txt"), NumberStyles.Float, CultureInfo.InvariantCulture, out var s) && s > 0)
            item.Duration = s >= 60 ? $"{(int)s / 60}:{(int)s % 60:00}" : $"0:{(int)Math.Round(s):00}";
    }

    /// <summary>Raised (UI thread) after a clip went to the recycle bin, with its path.</summary>
    public static event Action<string>? Deleted;

    public static void Delete(ClipItem item)
    {
        Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(item.Path,
            Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
            Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
        Deleted?.Invoke(item.Path);
    }
}
