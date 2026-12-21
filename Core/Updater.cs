using System.Net.Http;
using System.Text.Json;

namespace Clipr;

/// <summary>
/// Checks GitHub Releases for a newer Clipr-Setup.exe, downloads it and hands over to it.
/// Publishing a new release on the repository updates every installed copy at its next launch.
/// </summary>
public static class Updater
{
    /// <summary>
    /// Public repository that holds only the installers (the code is private). The old repository is still
    /// asked as a fallback, so copies are never stranded while it moves.
    /// </summary>
    public const string Repo = "Dwenyx/Clipr-releases";
    private static readonly string[] Repos = { Repo, "Dwenyx/Clipr" };
    private const string AssetName = "Clipr-Setup.exe";

    public sealed record Release(Version Version, string Tag, string Notes, string Url, long Size);

    public static Version Current =>
        typeof(Updater).Assembly.GetName().Version is { } v ? new Version(v.Major, v.Minor, Math.Max(0, v.Build)) : new Version(0, 0, 0);

    private static HttpClient Client()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Clipr-Updater/" + Current);
        http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return http;
    }

    /// <summary>Returns the latest release if it is newer than this copy, otherwise null. Never throws.</summary>
    public static async Task<Release?> CheckAsync()
    {
        Release? best = null;
        foreach (var repo in Repos)
        {
            var r = await CheckRepoAsync(repo);
            if (r != null && (best == null || r.Version > best.Version)) best = r;
        }
        return best;
    }

    private static async Task<Release?> CheckRepoAsync(string repo)
    {
        try
        {
            using var http = Client();
            using var resp = await http.GetAsync($"https://api.github.com/repos/{repo}/releases/latest");
            if (!resp.IsSuccessStatusCode) return null; // no release yet, private repo, offline…
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            var root = doc.RootElement;
            string tag = root.GetProperty("tag_name").GetString() ?? "";
            if (!Version.TryParse(tag.TrimStart('v', 'V'), out var v)) return null;
            v = new Version(v.Major, v.Minor, Math.Max(0, v.Build));
            if (v <= Current) return null;
            foreach (var a in root.GetProperty("assets").EnumerateArray())
            {
                if (!string.Equals(a.GetProperty("name").GetString(), AssetName, StringComparison.OrdinalIgnoreCase)) continue;
                string notes = root.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
                return new Release(v, tag, notes.Trim(), a.GetProperty("browser_download_url").GetString()!, a.GetProperty("size").GetInt64());
            }
        }
        catch (Exception ex) { Log.Write("Update check: " + ex.Message); }
        return null;
    }

    public static async Task<string> DownloadAsync(Release r, IProgress<double> progress, CancellationToken ct)
    {
        var dir = Path.Combine(Path.GetTempPath(), "Clipr-Update");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, $"Clipr-Setup-{r.Version}.exe");
        if (File.Exists(path) && new FileInfo(path).Length == r.Size) { progress.Report(1); return path; }

        using var http = Client();
        http.DefaultRequestHeaders.Accept.Clear();
        using var resp = await http.GetAsync(r.Url, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();
        long total = resp.Content.Headers.ContentLength ?? r.Size;
        await using (var src = await resp.Content.ReadAsStreamAsync(ct))
        await using (var dst = File.Create(path + ".part"))
        {
            var buf = new byte[1 << 16];
            long done = 0;
            int read;
            var sw = Stopwatch.StartNew();
            while ((read = await src.ReadAsync(buf, ct)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, read), ct);
                done += read;
                if (sw.ElapsedMilliseconds > 80) { sw.Restart(); progress.Report(total > 0 ? (double)done / total : 0); }
            }
        }
        if (new FileInfo(path + ".part").Length != r.Size) throw new IOException(Lang.T("Le téléchargement est incomplet, réessaie."));
        File.Move(path + ".part", path, overwrite: true);
        progress.Report(1);
        return path;
    }

    /// <summary>Starts the new installer in update mode (it closes this app, installs, then relaunches Clipr).</summary>
    public static void Launch(string setupPath) =>
        Process.Start(new ProcessStartInfo(setupPath, "--update") { UseShellExecute = true });
}
