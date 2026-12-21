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
        _favorite = ClipLibrary.IsFavorite(Path);
    }

    public string Path { get; }
    public string FileTitle => System.IO.Path.GetFileNameWithoutExtension(Path);
    /// <summary>True while the file still has the automatic name (then the date is shown as title).</summary>
    public bool HasAutoName => System.Text.RegularExpressions.Regex.IsMatch(FileTitle, @"^(Clip|Enregistrement|Capture) \d{4}-\d\d-\d\d \d\d-\d\d-\d\d( \(\d+\))?$");

    private bool _favorite;
    public bool IsFavorite { get => _favorite; set { _favorite = value; Changed(); } }
    /// <summary>Free recordings are saved as "Enregistrement …", replay clips as "Clip …".</summary>
    public bool IsRecording => System.IO.Path.GetFileName(Path).StartsWith("Enregistrement", StringComparison.OrdinalIgnoreCase);
    /// <summary>Screenshots are .png files.</summary>
    public bool IsImage => System.IO.Path.GetExtension(Path).Equals(".png", StringComparison.OrdinalIgnoreCase);
    public string Ext => System.IO.Path.GetExtension(Path);
    public DateTime Created { get; }
    public long SizeBytes { get; }

    public string Title => !HasAutoName ? FileTitle : Created.Date == DateTime.Today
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

    private static readonly string[] Exts = { ".mp4", ".png" };
    private static bool IsMedia(string path) => Exts.Contains(System.IO.Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
    private static IEnumerable<FileInfo> Media(DirectoryInfo d) => d.GetFiles().Where(f => IsMedia(f.Name));
    private static IEnumerable<string> MediaPaths(string dir) => Directory.GetFiles(dir).Where(IsMedia);

    /// <summary>Clips and screenshots directly in this folder, newest first.</summary>
    public static List<ClipItem> List(string folder)
    {
        if (!Directory.Exists(folder)) return new List<ClipItem>();
        return Media(new DirectoryInfo(folder))
            .OrderByDescending(f => f.LastWriteTime)
            .Select(f => new ClipItem(f))
            .ToList();
    }

    /// <summary>Clips in the folder and in its sub-folders (the user's collections), newest first.</summary>
    public static List<ClipItem> ListAll(string root)
    {
        if (!Directory.Exists(root)) return new List<ClipItem>();
        var files = new List<FileInfo>();
        void Walk(DirectoryInfo d, int depth)
        {
            try { files.AddRange(Media(d)); } catch { }
            if (depth < 8) foreach (var sub in FolderInfos(d.FullName)) Walk(sub, depth + 1);
        }
        Walk(new DirectoryInfo(root), 0);
        return files.OrderByDescending(f => f.LastWriteTime).Select(f => new ClipItem(f)).ToList();
    }

    public static List<ClipItem> Favorites(string root) => ListAll(root).Where(c => c.IsFavorite).ToList();

    private static IEnumerable<DirectoryInfo> FolderInfos(string root) =>
        new DirectoryInfo(root).GetDirectories()
            .Where(d => !d.Attributes.HasFlag(FileAttributes.Hidden) && !d.Name.StartsWith('.'));

    /// <summary>Screenshots live in their own folder inside the clips folder, with their own sub-folders.</summary>
    public const string ShotsFolderName = "Captures";
    public static string ShotsDir(string root) => System.IO.Path.Combine(root, ShotsFolderName);

    /// <summary>Screenshots taken before 0.8.1 were saved next to the clips: move them to the Captures folder.</summary>
    public static void MigrateShots(string root)
    {
        try
        {
            if (!Directory.Exists(root)) return;
            var old = Directory.GetFiles(root, "Capture *.png");
            if (old.Length == 0) return;
            string dir = ShotsDir(root);
            Directory.CreateDirectory(dir);
            foreach (var f in old) MoveFile(f, Unique(dir, System.IO.Path.GetFileNameWithoutExtension(f), ".png"));
        }
        catch (Exception ex) { Log.Write("Migrate shots: " + ex.Message); }
    }

    /// <summary>The user's folders inside a folder, sorted by name (the Captures folder is not a clip folder).</summary>
    public static List<string> Folders(string root)
    {
        if (!Directory.Exists(root)) return new List<string>();
        try { return FolderInfos(root).Where(d => !(d.Name.Equals(ShotsFolderName, StringComparison.OrdinalIgnoreCase) && IsClipsRoot(root))).OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase).Select(d => d.FullName).ToList(); }
        catch { return new List<string>(); }
    }

    /// <summary>Videos directly inside a folder (newest first) and its sub-folders: what a folder tile shows.</summary>
    public static (List<ClipItem> videos, int folders) Peek(string folder)
    {
        try
        {
            var vids = List(folder);
            return (vids, Folders(folder).Count);
        }
        catch { return (new List<ClipItem>(), 0); }
    }

    /// <summary>Set by the app: the main clips folder (so its Captures sub-folder can be told apart).</summary>
    public static string? ClipsRoot { get; set; }
    private static bool IsClipsRoot(string dir) =>
        ClipsRoot != null && string.Equals(System.IO.Path.GetFullPath(dir).TrimEnd('\\', '/'), System.IO.Path.GetFullPath(ClipsRoot).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

    /// <summary>True when "inner" is "outer" itself or somewhere inside it.</summary>
    public static bool IsInside(string inner, string outer)
    {
        string a = System.IO.Path.GetFullPath(inner).TrimEnd('\\', '/') + System.IO.Path.DirectorySeparatorChar;
        string b = System.IO.Path.GetFullPath(outer).TrimEnd('\\', '/') + System.IO.Path.DirectorySeparatorChar;
        return a.StartsWith(b, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Favorites follow a folder that moved or was renamed.</summary>
    private static void RemapFavs(string from, string to)
    {
        string prefix = from.TrimEnd('\\', '/') + System.IO.Path.DirectorySeparatorChar;
        var moved = Favs.Where(f => f.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList();
        foreach (var f in moved) { Favs.Remove(f); Favs.Add(System.IO.Path.Combine(to, f[prefix.Length..])); }
        if (moved.Count > 0) SaveFavs();
    }

    /// <summary>Puts a folder inside another one (or back into a parent). Returns the new path, or null.</summary>
    public static string? MoveFolder(string folder, string into)
    {
        if (IsInside(into, folder)) return null; // can't go inside itself
        if (string.Equals(System.IO.Path.GetDirectoryName(folder.TrimEnd('\\', '/')), into.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)) return null;
        Directory.CreateDirectory(into);
        string to = Unique(into, System.IO.Path.GetFileName(folder.TrimEnd('\\', '/')), "");
        Directory.Move(folder, to);
        RemapFavs(folder, to); RemapStyles(folder, to);
        Changed?.Invoke();
        return to;
    }

    /// <summary>Makes a new folder in "dir" holding two clips (drop a clip on another one).</summary>
    public static string GroupInNewFolder(string dir, ClipItem a, ClipItem b)
    {
        string folder = Unique(dir, "Nouveau dossier", "");
        Directory.CreateDirectory(folder);
        foreach (var c in new[] { a, b }) MoveFile(c.Path, Unique(folder, c.FileTitle, c.Ext));
        Changed?.Invoke();
        return folder;
    }

    public static int CountIn(string folder)
    {
        try { return Directory.Exists(folder) ? MediaPaths(folder).Count() : 0; } catch { return 0; }
    }

    /// <summary>Raised (UI thread) after a rename, a move, a folder change or a favorite toggle.</summary>
    public static event Action? Changed;
    public static void NotifyChanged() => Changed?.Invoke();

    // ---------------- favorites ----------------

    private static readonly string FavFile = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Clipr", "favorites.json");
    private static HashSet<string>? _favs;

    private static HashSet<string> Favs
    {
        get
        {
            if (_favs != null) return _favs;
            _favs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (File.Exists(FavFile))
                    foreach (var p in System.Text.Json.JsonSerializer.Deserialize<List<string>>(File.ReadAllText(FavFile)) ?? new()) _favs.Add(p);
            }
            catch (Exception ex) { Log.Write("Favorites: " + ex.Message); }
            return _favs;
        }
    }

    private static void SaveFavs()
    {
        try
        {
            Favs.RemoveWhere(p => !File.Exists(p));
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(FavFile)!);
            File.WriteAllText(FavFile, System.Text.Json.JsonSerializer.Serialize(Favs.ToList()));
        }
        catch (Exception ex) { Log.Write("Favorites save: " + ex.Message); }
    }

    public static bool IsFavorite(string path) => Favs.Contains(path);

    public static void SetFavorite(ClipItem item, bool on)
    {
        if (on) Favs.Add(item.Path); else Favs.Remove(item.Path);
        SaveFavs();
        item.IsFavorite = on;
        Changed?.Invoke();
    }

    // ---------------- folder look (color + icon), kept in %APPDATA%\Clipr\folders.json ----------------

    public sealed class FolderStyle
    {
        public string Color { get; set; } = "Jaune";
        public string Icon { get; set; } = "";
        /// <summary>PNG of a game's icon (folders created for a game); shown when Icon is "logo".</summary>
        public string Logo { get; set; } = "";
    }

    private static readonly string StyleFile = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Clipr", "folders.json");
    private static Dictionary<string, FolderStyle>? _styles;

    private static Dictionary<string, FolderStyle> Styles
    {
        get
        {
            if (_styles != null) return _styles;
            _styles = new Dictionary<string, FolderStyle>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (File.Exists(StyleFile))
                    foreach (var kv in System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, FolderStyle>>(File.ReadAllText(StyleFile)) ?? new())
                        _styles[kv.Key] = kv.Value;
            }
            catch (Exception ex) { Log.Write("Folder styles: " + ex.Message); }
            return _styles;
        }
    }

    private static void SaveStyles()
    {
        try
        {
            foreach (var k in Styles.Keys.Where(k => !Directory.Exists(k)).ToList()) Styles.Remove(k);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(StyleFile)!);
            File.WriteAllText(StyleFile, System.Text.Json.JsonSerializer.Serialize(Styles));
        }
        catch (Exception ex) { Log.Write("Folder styles save: " + ex.Message); }
    }

    public static FolderStyle StyleOf(string folder) => Styles.TryGetValue(folder.TrimEnd('\\', '/'), out var st) ? st : new FolderStyle();

    public static void SetStyle(string folder, string? color = null, string? icon = null, string? logo = null)
    {
        var key = folder.TrimEnd('\\', '/');
        var st = StyleOf(key);
        var copy = new FolderStyle { Color = color ?? st.Color, Icon = icon ?? st.Icon, Logo = logo ?? st.Logo };
        Styles[key] = copy;
        SaveStyles();
    }

    /// <summary>Styles follow a folder that moved or was renamed (and its sub-folders).</summary>
    private static void RemapStyles(string from, string to)
    {
        from = from.TrimEnd('\\', '/'); to = to.TrimEnd('\\', '/');
        var moved = Styles.Keys.Where(k => k.Equals(from, StringComparison.OrdinalIgnoreCase) ||
                                           k.StartsWith(from + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)).ToList();
        foreach (var k in moved) { var v = Styles[k]; Styles.Remove(k); Styles[to + k[from.Length..]] = v; }
        if (moved.Count > 0) SaveStyles();
    }

    // ---------------- rename / move / folders ----------------

    private static readonly char[] Bad = System.IO.Path.GetInvalidFileNameChars();

    public static string CleanName(string name)
    {
        var clean = new string(name.Trim().Select(c => Bad.Contains(c) ? ' ' : c).ToArray()).Trim().TrimEnd('.');
        return clean.Length > 120 ? clean[..120] : clean;
    }

    private static string Unique(string dir, string name, string ext)
    {
        string path = System.IO.Path.Combine(dir, name + ext);
        for (int i = 2; File.Exists(path) || (ext == "" && Directory.Exists(path)); i++)
            path = System.IO.Path.Combine(dir, $"{name} ({i}){ext}");
        return path;
    }

    /// <summary>Moves a clip file (rename or other folder) and keeps its preview and favorite state.</summary>
    private static string MoveFile(string from, string to)
    {
        string oldKey = Key(from);
        File.Move(from, to);
        try
        {
            string newKey = Key(to);
            foreach (var ext in new[] { ".jpg", ".txt" })
                if (File.Exists(oldKey + ext) && !File.Exists(newKey + ext)) File.Move(oldKey + ext, newKey + ext);
        }
        catch { }
        if (Favs.Remove(from)) { Favs.Add(to); SaveFavs(); }
        return to;
    }

    /// <summary>Renames a clip. Returns the new path, or null when the name is empty or unchanged.</summary>
    public static string? Rename(ClipItem item, string newName)
    {
        string name = CleanName(newName);
        if (name.Length == 0 || name == item.FileTitle) return null;
        string dir = System.IO.Path.GetDirectoryName(item.Path)!;
        string to = Unique(dir, name, item.Ext);
        MoveFile(item.Path, to);
        Changed?.Invoke();
        return to;
    }

    /// <summary>Moves a clip into a folder (or back to the main folder).</summary>
    public static string? MoveTo(ClipItem item, string folder)
    {
        if (string.Equals(System.IO.Path.GetDirectoryName(item.Path), folder.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)) return null;
        Directory.CreateDirectory(folder);
        string to = Unique(folder, item.FileTitle, item.Ext);
        MoveFile(item.Path, to);
        Changed?.Invoke();
        return to;
    }

    /// <summary>
    /// Files a new clip or capture in the folder of the game it shows (created with the game's logo the
    /// first time). An existing folder with that name is reused, even if it was moved into another one.
    /// </summary>
    public static string FileIntoGame(string root, string file, GameDetector.Game game)
    {
        string name = CleanName(game.Name);
        if (name.Length == 0) return file;
        string? folder = null;
        try
        {
            folder = new DirectoryInfo(root).EnumerateDirectories(name, SearchOption.AllDirectories)
                .Where(d => !(IsClipsRoot(root) && d.FullName.StartsWith(ShotsDir(root) + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
                .OrderBy(d => d.FullName.Length).FirstOrDefault()?.FullName;
        }
        catch { }
        bool created = folder == null;
        folder ??= System.IO.Path.Combine(root, name);
        Directory.CreateDirectory(folder);
        var st = StyleOf(folder);
        if (created || string.IsNullOrEmpty(st.Logo) || !File.Exists(st.Logo))
        {
            var logo = GameDetector.SaveLogo(game);
            if (logo != null) SetStyle(folder, icon: created || st.Icon == "" ? "logo" : null, logo: logo);
        }
        string to = Unique(folder, System.IO.Path.GetFileNameWithoutExtension(file), System.IO.Path.GetExtension(file));
        MoveFile(file, to);
        return to;
    }

    public static string CreateFolder(string root, string name)
    {
        string clean = CleanName(name);
        if (clean.Length == 0) clean = "Nouveau dossier";
        Directory.CreateDirectory(root);
        string path = Unique(root, clean, "");
        Directory.CreateDirectory(path);
        Changed?.Invoke();
        return path;
    }

    public static string? RenameFolder(string folder, string newName)
    {
        string clean = CleanName(newName);
        if (clean.Length == 0 || clean == System.IO.Path.GetFileName(folder)) return null;
        string to = Unique(System.IO.Path.GetDirectoryName(folder)!, clean, "");
        Directory.Move(folder, to);
        RemapFavs(folder, to); RemapStyles(folder, to);
        Changed?.Invoke();
        return to;
    }

    /// <summary>Deletes a folder; what it holds (clips and folders) goes up one level, nothing is lost.</summary>
    public static void DeleteFolder(string folder)
    {
        string parent = System.IO.Path.GetDirectoryName(folder.TrimEnd('\\', '/'))!;
        foreach (var f in MediaPaths(folder).ToList())
            MoveFile(f, Unique(parent, System.IO.Path.GetFileNameWithoutExtension(f), System.IO.Path.GetExtension(f)));
        foreach (var d in Folders(folder))
        {
            string to = Unique(parent, System.IO.Path.GetFileName(d), "");
            Directory.Move(d, to);
            RemapFavs(d, to); RemapStyles(d, to);
        }
        try { Directory.Delete(folder, false); }
        catch { Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(folder, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); }
        Changed?.Invoke();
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
        if (item.IsImage)
        {
            try { item.Thumb = await Task.Run(() => Decode(item.Path, 384)); }
            catch (Exception ex) { Log.Write("Image: " + ex.Message); }
            return;
        }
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
            item.Thumb = await Task.Run(() => Decode(key + ".jpg", 384));
        }
        if (File.Exists(key + ".txt") &&
            double.TryParse(File.ReadAllText(key + ".txt"), NumberStyles.Float, CultureInfo.InvariantCulture, out var s) && s > 0)
            item.Duration = s >= 60 ? $"{(int)s / 60}:{(int)s % 60:00}" : $"0:{(int)Math.Round(s):00}";
    }

    /// <summary>Decodes an image without locking the file (0 = full size).</summary>
    public static BitmapImage Decode(string path, int width)
    {
        var b = new BitmapImage();
        b.BeginInit();
        b.CacheOption = BitmapCacheOption.OnLoad;
        b.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
        if (width > 0) b.DecodePixelWidth = width;
        b.UriSource = new Uri(path);
        b.EndInit();
        b.Freeze();
        return b;
    }

    /// <summary>Raised (UI thread) after a clip went to the recycle bin, with its path.</summary>
    public static event Action<string>? Deleted;

    public static void Delete(ClipItem item)
    {
        Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(item.Path,
            Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
            Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
        if (Favs.Remove(item.Path)) SaveFavs();
        Deleted?.Invoke(item.Path);
    }
}
