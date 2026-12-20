using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Clipr;

/// <summary>
/// Finds the game being played (the app in the foreground) so clips can be filed in a folder named after it,
/// with the game's own icon as the folder logo. Costs nothing: one Win32 call every few seconds.
/// </summary>
public static class GameDetector
{
    public sealed record Game(string Name, string ExePath);

    /// <summary>Process name (without .exe) → nice name, for games whose files don't say it well.</summary>
    private static readonly Dictionary<string, string> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        ["RobloxPlayerBeta"] = "Roblox", ["Windows10Universal"] = "Roblox",
        ["Minecraft.Windows"] = "Minecraft", ["MinecraftLauncher"] = "Minecraft",
        ["FortniteClient-Win64-Shipping"] = "Fortnite", ["VALORANT-Win64-Shipping"] = "Valorant",
        ["League of Legends"] = "League of Legends", ["cs2"] = "Counter-Strike 2", ["csgo"] = "Counter-Strike",
        ["GTA5"] = "GTA V", ["GTA5_Enhanced"] = "GTA V", ["PlayGTAV"] = "GTA V", ["RDR2"] = "Red Dead Redemption 2",
        ["RocketLeague"] = "Rocket League", ["r5apex"] = "Apex Legends", ["r5apex_dx12"] = "Apex Legends",
        ["Overwatch"] = "Overwatch 2", ["cod"] = "Call of Duty", ["ModernWarfare"] = "Call of Duty",
        ["FallGuys_client_game"] = "Fall Guys", ["Among Us"] = "Among Us", ["destiny2"] = "Destiny 2",
        ["dota2"] = "Dota 2", ["TslGame"] = "PUBG", ["RainbowSix"] = "Rainbow Six Siege", ["RainbowSix_Vulkan"] = "Rainbow Six Siege",
        ["Terraria"] = "Terraria", ["eldenring"] = "Elden Ring", ["Cyberpunk2077"] = "Cyberpunk 2077",
        ["FC25"] = "EA FC 25", ["FC26"] = "EA FC 26", ["Brawlhalla"] = "Brawlhalla", ["MarvelRivals"] = "Marvel Rivals",
        ["Marvel-Win64-Shipping"] = "Marvel Rivals", ["DeadByDaylight-Win64-Shipping"] = "Dead by Daylight",
        ["GenshinImpact"] = "Genshin Impact", ["ZenlessZoneZero"] = "Zenless Zone Zero", ["StarRail"] = "Honkai Star Rail",
        ["TheFinals"] = "The Finals", ["Discovery"] = "The Finals", ["Palworld-Win64-Shipping"] = "Palworld",
        ["Rust"] = "Rust", ["RustClient"] = "Rust", ["Warframe.x64"] = "Warframe", ["Hearthstone"] = "Hearthstone",
        ["Wow"] = "World of Warcraft", ["osu!"] = "osu!", ["HollowKnight"] = "Hollow Knight",
    };

    /// <summary>Everyday apps that are never filed as a game.</summary>
    private static readonly HashSet<string> NotGames = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer", "Clipr", "chrome", "msedge", "firefox", "opera", "opera_gx", "brave", "vivaldi", "arc",
        "Discord", "DiscordPTB", "DiscordCanary", "Spotify", "Teams", "ms-teams", "slack", "Telegram", "WhatsApp",
        "Code", "devenv", "rider64", "idea64", "WindowsTerminal", "cmd", "powershell", "pwsh", "conhost", "notepad", "Notepad++",
        "Taskmgr", "SystemSettings", "ApplicationFrameHost", "ShellExperienceHost", "StartMenuExperienceHost", "SearchHost",
        "SearchApp", "LockApp", "TextInputHost", "dwm", "steam", "steamwebhelper", "EpicGamesLauncher", "Battle.net",
        "RiotClientServices", "RiotClientUx", "EADesktop", "Origin", "upc", "GalaxyClient", "XboxPcApp", "GameBar",
        "RobloxStudioBeta", "obs64", "obs32", "vlc", "Photos", "mspaint", "WINWORD", "EXCEL", "POWERPNT", "OUTLOOK", "olk",
        "Medal", "NVIDIA Overlay", "NVIDIA app", "Claude", "ChatGPT", "Figma", "Notion", "Zoom", "msedgewebview2",
    };

    /// <summary>Folders that only hold games.</summary>
    private static readonly string[] GameDirs =
    {
        @"\steamapps\common\", @"\Epic Games\", @"\Riot Games\", @"\GOG Galaxy\Games\", @"\XboxGames\",
        @"\Ubisoft Game Launcher\games\", @"\EA Games\", @"\Battle.net\", @"\Roblox\Versions\", @"\Games\",
    };

    private static Game? _last;
    private static DateTime _lastSeen;
    private static System.Threading.Timer? _timer;

    /// <summary>Remembers the last game in the foreground (a clip saved from Clipr's window still goes to that game).</summary>
    public static void StartWatching()
    {
        _timer ??= new System.Threading.Timer(_ => { try { Seen(); } catch { } }, null, 0, 4000);
    }

    private static Game? Seen()
    {
        var g = Foreground();
        if (g != null) { _last = g; _lastSeen = DateTime.UtcNow; }
        return g;
    }

    /// <summary>The game in the foreground now, else the one played in the last few minutes.</summary>
    public static Game? Current(TimeSpan? recent = null)
    {
        try
        {
            var g = Seen();
            if (g != null) return g;
        }
        catch (Exception ex) { Log.Write("Game detection: " + ex.Message); }
        return _last != null && DateTime.UtcNow - _lastSeen < (recent ?? TimeSpan.FromMinutes(3)) ? _last : null;
    }

    /// <summary>The last game seen since a moment (for a free recording: the game played during it).</summary>
    public static Game? SeenSince(DateTime utc) => _last != null && _lastSeen >= utc ? _last : null;

    private static Game? Foreground()
    {
        IntPtr hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return null;
        GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == 0 || pid == Environment.ProcessId) return null;
        string? path = ProcessPath(pid);
        if (string.IsNullOrEmpty(path)) return null;
        string proc = Path.GetFileNameWithoutExtension(path);
        if (NotGames.Contains(proc)) return null;
        if (Known.TryGetValue(proc, out var known)) return new Game(known, path);
        if (proc.Equals("javaw", StringComparison.OrdinalIgnoreCase) && WindowTitle(hwnd).StartsWith("Minecraft", StringComparison.OrdinalIgnoreCase))
            return new Game("Minecraft", path);

        bool inGameDir = GameDirs.Any(d => path.Contains(d, StringComparison.OrdinalIgnoreCase));
        if (!inGameDir && !IsFullscreen(hwnd)) return null;
        if (path.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase)) return null;
        string? name = NameFromPath(path);
        return string.IsNullOrWhiteSpace(name) ? null : new Game(name, path);
    }

    private static string? NameFromPath(string path)
    {
        // Steam: ...\steamapps\common\<Game name>\...
        int i = path.IndexOf(@"\steamapps\common\", StringComparison.OrdinalIgnoreCase);
        if (i >= 0)
        {
            var rest = path[(i + @"\steamapps\common\".Length)..];
            int slash = rest.IndexOf('\\');
            if (slash > 0) return rest[..slash];
        }
        try
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            foreach (var n in new[] { info.ProductName, info.FileDescription })
                if (!string.IsNullOrWhiteSpace(n) && n.Length <= 40 && !n.Contains("Unreal", StringComparison.OrdinalIgnoreCase)
                    && !n.Contains("Unity", StringComparison.OrdinalIgnoreCase) && !n.Contains("BootstrapPackagedGame", StringComparison.OrdinalIgnoreCase))
                    return n.Trim();
        }
        catch { }
        string proc = Path.GetFileNameWithoutExtension(path);
        foreach (var junk in new[] { "-Win64-Shipping", "_x64", "-x64", "64", "_dx12", "_dx11", "Client" })
            if (proc.EndsWith(junk, StringComparison.OrdinalIgnoreCase) && proc.Length > junk.Length) proc = proc[..^junk.Length];
        return proc;
    }

    // ---------------- the game's logo (its own icon) ----------------

    private static readonly string LogoDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Clipr", "logos");

    /// <summary>Saves the game's icon as a PNG (256 px when the game has one) and returns its path.</summary>
    public static string? SaveLogo(Game game)
    {
        try
        {
            Directory.CreateDirectory(LogoDir);
            string file = Path.Combine(LogoDir, ClipLibrary.CleanName(game.Name) + ".png");
            if (File.Exists(file) && new FileInfo(file).Length > 0) return file;
            BitmapSource? img = ShellIcon(game.ExePath, 256);
            if (img == null)
            {
                using var ico = System.Drawing.Icon.ExtractAssociatedIcon(game.ExePath);
                if (ico == null) return null;
                using var bmp = ico.ToBitmap();
                bmp.Save(file, System.Drawing.Imaging.ImageFormat.Png);
                return file;
            }
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(img));
            using (var fs = File.Create(file)) enc.Save(fs);
            return file;
        }
        catch (Exception ex) { Log.Write("Game logo: " + ex.Message); return null; }
    }

    /// <summary>Large icon through the shell (keeps transparency, unlike ExtractAssociatedIcon's 32 px).</summary>
    private static BitmapSource? ShellIcon(string path, int size)
    {
        IntPtr hbmp = IntPtr.Zero;
        try
        {
            SHCreateItemFromParsingName(path, IntPtr.Zero, typeof(IShellItemImageFactory).GUID, out var factory);
            const int BiggerSizeOk = 0x1, IconOnly = 0x4;
            if (factory.GetImage(new SIZE { cx = size, cy = size }, BiggerSizeOk | IconOnly, out hbmp) != 0 || hbmp == IntPtr.Zero) return null;
            if (GetObject(hbmp, Marshal.SizeOf<BITMAP>(), out BITMAP bm) == 0 || bm.bmWidth <= 0) return null;
            int w = bm.bmWidth, h = bm.bmHeight;
            var bi = new BITMAPINFOHEADER { biSize = Marshal.SizeOf<BITMAPINFOHEADER>(), biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
            var px = new byte[w * h * 4];
            IntPtr dc = GetDC(IntPtr.Zero);
            try { if (GetDIBits(dc, hbmp, 0, (uint)h, px, ref bi, 0) == 0) return null; }
            finally { ReleaseDC(IntPtr.Zero, dc); }
            var src = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, px, w * 4);
            src.Freeze();
            return src;
        }
        catch { return null; }
        finally { if (hbmp != IntPtr.Zero) DeleteObject(hbmp); }
    }

    // ---------------- Win32 ----------------

    private static string? ProcessPath(uint pid)
    {
        IntPtr h = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
        if (h == IntPtr.Zero) return null;
        try
        {
            var sb = new StringBuilder(1024);
            int len = sb.Capacity;
            return QueryFullProcessImageName(h, 0, sb, ref len) ? sb.ToString() : null;
        }
        finally { CloseHandle(h); }
    }

    private static string WindowTitle(IntPtr hwnd)
    {
        var sb = new StringBuilder(256);
        GetWindowText(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    private static bool IsFullscreen(IntPtr hwnd)
    {
        if (!GetWindowRect(hwnd, out RECT r)) return false;
        var screen = System.Windows.Forms.Screen.FromHandle(hwnd).Bounds;
        return r.Left <= screen.Left && r.Top <= screen.Top && r.Right >= screen.Right && r.Bottom >= screen.Bottom;
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int max);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int size);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll")] private static extern int GetObject(IntPtr h, int size, out BITMAP bm);
    [DllImport("gdi32.dll")] private static extern int GetDIBits(IntPtr dc, IntPtr bmp, uint start, uint lines, [Out] byte[] bits, ref BITMAPINFOHEADER bi, uint usage);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void SHCreateItemFromParsingName(string path, IntPtr bc, [MarshalAs(UnmanagedType.LPStruct)] Guid riid, out IShellItemImageFactory factory);

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr hbmp);
    }

    [StructLayout(LayoutKind.Sequential)] private struct SIZE { public int cx, cy; }
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAP { public int bmType, bmWidth, bmHeight, bmWidthBytes; public ushort bmPlanes, bmBitsPixel; public IntPtr bmBits; }
    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public int biSize, biWidth, biHeight; public short biPlanes, biBitCount;
        public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
    }
}
