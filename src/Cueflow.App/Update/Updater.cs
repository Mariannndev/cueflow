using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Cueflow.Core;

namespace Cueflow.Update;

internal sealed record UpdateInfo(Version Version, string Tag, string Notes, string AssetName, string AssetUrl, string? Sha256, string? Sha256Url, string PageUrl);

/// <summary>
/// Updates from GitHub Releases: checks <c>/repos/{owner}/{repo}/releases</c>, picks the package of the same kind
/// as the running copy (the one-file <c>Cueflow-*-win-x64.exe</c>, or the <c>Cueflow-*-win-x64.zip</c> for a folder of
/// files), downloads it, verifies its SHA-256 (the asset digest GitHub reports, or a <c>.sha256</c> file next to it;
/// no hash, no install), and lets the new exe swap the files after this process has exited (<c>--apply-update</c>),
/// then restarts. Anything that fails leaves the old version running.
/// </summary>
internal sealed class Updater : IDisposable
{
    private readonly ConfigStore _config;
    private Timer? _timer;

    public Updater(ConfigStore config) => _config = config;

    public static Version Current { get; } = Normalize(typeof(Updater).Assembly.GetName().Version ?? new Version(0, 0));

    public UpdateInfo? Available { get; private set; }
    public string Status { get; private set; } = "";

    public event EventHandler? Changed;

    private static string UpdatesFolder => Core.AppFolders.In("updates");

    /// <summary>Running as the one-file exe (the release download): no Cueflow.dll next to it, unlike a folder install.</summary>
    private static bool OneFile => !File.Exists(Path.Combine(AppContext.BaseDirectory, "Cueflow.dll"));

    /// <summary>First check 90 s after start (never on the boot path), then daily.</summary>
    public void Start()
    {
        _ = Task.Run(CleanUp);
        _timer = new Timer(_ =>
        {
            var u = _config.Current.Update;
            if (u.AutoCheck && !string.IsNullOrWhiteSpace(u.Repository)) _ = CheckAsync();
        }, null, TimeSpan.FromSeconds(90), TimeSpan.FromHours(24));
    }

    /// <summary>Old packages and backups: keep the newest backup (a week) for a manual rollback, drop the rest.</summary>
    private static void CleanUp()
    {
        try
        {
            if (!Directory.Exists(UpdatesFolder)) return;
            foreach (var dir in Directory.GetDirectories(UpdatesFolder))
            {
                var name = Path.GetFileName(dir);
                bool oldPackage = TryVersion(name, out var v) && v <= Current;
                var backups = Directory.GetDirectories(UpdatesFolder, "backup-*").OrderByDescending(d => d).ToList();
                bool oldBackup = name.StartsWith("backup-") && (backups.IndexOf(dir) > 0 || Directory.GetCreationTimeUtc(dir) < DateTime.UtcNow.AddDays(-7));
                if (oldPackage || oldBackup) Directory.Delete(dir, recursive: true);
            }
        }
        catch (Exception ex) { Log.Info($"Update cleanup: {ex.Message}"); }
    }

    private HttpClient Http(TimeSpan timeout)
    {
        var http = new HttpClient { Timeout = timeout };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"Cueflow-Updater/{Current}");
        http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        http.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
        return http;
    }

    public async Task<UpdateInfo?> CheckAsync(bool manual = false)
    {
        var u = _config.Current.Update;
        var repo = u.Repository?.Trim().Trim('/');
        if (string.IsNullOrEmpty(repo) || repo.Count(c => c == '/') != 1) { SetStatus("update.noRepo"); return null; }
        try
        {
            SetStatus("update.checking");
            using var http = Http(TimeSpan.FromSeconds(15));
            var json = await http.GetStringAsync($"{u.ApiBase.TrimEnd('/')}/repos/{repo}/releases?per_page=10");
            using var doc = JsonDocument.Parse(json);
            UpdateInfo? best = null;
            foreach (var rel in doc.RootElement.EnumerateArray())
            {
                if (rel.GetProperty("draft").GetBoolean()) continue;
                if (rel.GetProperty("prerelease").GetBoolean() && !u.IncludePrerelease) continue;
                var tag = rel.GetProperty("tag_name").GetString() ?? "";
                if (!TryVersion(tag, out var v)) continue;
                if (best is not null && v <= best.Version) continue;
                var info = Pick(rel, v, tag);
                if (info is not null) best = info;
            }
            if (best is null || best.Version <= Current || (!manual && best.Tag == u.SkippedVersion))
            {
                Available = null;
                SetStatus("update.upToDate");
                return null;
            }
            Available = best;
            Log.Info($"Update available: {best.Tag} ({best.AssetName})");
            SetStatus("update.available");
            return best;
        }
        catch (Exception ex)
        {
            Log.Info($"Update check failed: {ex.Message}");
            SetStatus("update.failed");
            return null;
        }
    }

    private static UpdateInfo? Pick(JsonElement rel, Version v, string tag)
    {
        JsonElement? zip = null;
        string? shaUrl = null;
        // The same kind as what runs: a one-file exe is replaced by the new one-file exe (it needs no .NET installed),
        // a folder of files by the zip.
        var kind = OneFile ? ".exe" : ".zip";
        var assets = rel.GetProperty("assets").EnumerateArray().ToList();
        foreach (var a in assets)
        {
            var name = a.GetProperty("name").GetString() ?? "";
            if (!name.EndsWith(kind, StringComparison.OrdinalIgnoreCase)) continue;
            bool preferred = name.Contains("win", StringComparison.OrdinalIgnoreCase) && name.Contains("x64", StringComparison.OrdinalIgnoreCase);
            if (zip is null || preferred) zip = a;
        }
        if (zip is not { } z) return null;
        var zipName = z.GetProperty("name").GetString()!;
        foreach (var a in assets)
            if (string.Equals(a.GetProperty("name").GetString(), zipName + ".sha256", StringComparison.OrdinalIgnoreCase))
                shaUrl = a.GetProperty("browser_download_url").GetString();
        string? digest = z.TryGetProperty("digest", out var d) && d.ValueKind == JsonValueKind.String && d.GetString()!.StartsWith("sha256:")
            ? d.GetString()![7..] : null;
        return new UpdateInfo(v, tag, rel.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "", zipName,
            z.GetProperty("browser_download_url").GetString()!, digest, shaUrl, rel.TryGetProperty("html_url", out var h) ? h.GetString() ?? "" : "");
    }

    public static bool TryVersion(string tag, out Version v)
    {
        var s = tag.Trim().TrimStart('v', 'V');
        int dash = s.IndexOfAny(new[] { '-', '+' });
        if (dash >= 0) s = s[..dash];
        if (Version.TryParse(s.Contains('.') ? s : s + ".0", out var parsed)) { v = Normalize(parsed); return true; }
        v = new Version(0, 0);
        return false;
    }

    private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));

    public void Skip()
    {
        if (Available is null) return;
        _config.Current.Update.SkippedVersion = Available.Tag;
        _config.Save();
        Available = null;
        SetStatus("update.upToDate");
    }

    /// <summary>Download, verify, unpack, hand over to the new exe. Returns true when the app should now exit.</summary>
    public async Task<bool> InstallAsync(IProgress<double>? progress = null)
    {
        var info = Available;
        if (info is null) return false;
        try
        {
            SetStatus("update.downloading");
            var dir = Path.Combine(UpdatesFolder, info.Tag);
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
            Directory.CreateDirectory(dir);
            var packagePath = Path.Combine(dir, info.AssetName);

            using var http = Http(TimeSpan.FromMinutes(10));
            var expected = info.Sha256;
            if (expected is null && info.Sha256Url is not null)
                expected = (await http.GetStringAsync(info.Sha256Url)).Trim().Split(' ', '\t', '\n')[0];
            if (expected is null || expected.Length != 64) throw new InvalidOperationException("the release has no SHA-256 for the package");

            using (var resp = await http.GetAsync(info.AssetUrl, HttpCompletionOption.ResponseHeadersRead))
            {
                resp.EnsureSuccessStatusCode();
                long total = resp.Content.Headers.ContentLength ?? 0, done = 0;
                await using var src = await resp.Content.ReadAsStreamAsync();
                await using var dst = File.Create(packagePath);
                var buf = new byte[81920];
                int n;
                while ((n = await src.ReadAsync(buf)) > 0)
                {
                    await dst.WriteAsync(buf.AsMemory(0, n));
                    done += n;
                    if (total > 0) progress?.Report(done / (double)total);
                }
            }

            SetStatus("update.verifying");
            string actual;
            await using (var f = File.OpenRead(packagePath)) actual = Convert.ToHexString(await SHA256.HashDataAsync(f));
            if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"SHA-256 mismatch ({actual[..12]}… ≠ {expected[..Math.Min(12, expected.Length)]}…)");

            var staging = Path.Combine(dir, "files");
            string exe, root, installDir, startName;
            if (info.AssetName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                // The new exe takes the place and the name of the running one, so shortcuts and autostart still find it.
                var running = Environment.ProcessPath ?? throw new InvalidOperationException("the running exe is unknown");
                installDir = Path.GetDirectoryName(running)!;
                startName = Path.GetFileName(running);
                Directory.CreateDirectory(staging);
                exe = Path.Combine(staging, startName);
                File.Move(packagePath, exe);
                root = staging;
            }
            else
            {
                ZipFile.ExtractToDirectory(packagePath, staging);
                // Packages may hold a top folder; find the exe.
                exe = Directory.EnumerateFiles(staging, "Cueflow.exe", SearchOption.AllDirectories).FirstOrDefault()
                    ?? throw new InvalidOperationException("Cueflow.exe not found in the package");
                root = Path.GetDirectoryName(exe)!;
                installDir = AppContext.BaseDirectory.TrimEnd('\\');
                startName = "Cueflow.exe";
            }

            var psi = new ProcessStartInfo(exe)
            {
                UseShellExecute = true,
                WorkingDirectory = root,
                ArgumentList = { "--apply-update", root, installDir, Environment.ProcessId.ToString(), startName },
            };
            // Installed under Program Files: Windows asks for permission (UAC) to replace the files.
            if (!CanWrite(installDir)) psi.Verb = "runas";
            Log.Info($"Update {info.Tag}: verified, handing over to {exe}");
            Process.Start(psi);
            SetStatus("update.restarting");
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn($"Update failed: {ex.Message}");
            Status = Loc.T("update.installFailed", ex.Message);
            Changed?.Invoke(this, EventArgs.Empty);
            return false;
        }
    }

    private static bool CanWrite(string dir)
    {
        try
        {
            var probe = Path.Combine(dir, $".write-test-{Guid.NewGuid():N}");
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return true;
        }
        catch { return false; }
    }

    private void SetStatus(string key)
    {
        Status = key == "update.available" && Available is { } a ? Loc.T(key, a.Tag) : Loc.T(key, Current.ToString(3));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose() => _timer?.Dispose();

    // ---------- the new exe's side ----------

    /// <summary>
    /// Cueflow.exe --apply-update &lt;from&gt; &lt;to&gt; &lt;pid&gt; [exe name]: waits for the old process, copies the new files
    /// over (the replaced ones go to a backup and come back if anything fails), starts the updated app.
    /// </summary>
    public static int Apply(string from, string to, int pid, string start = "Cueflow.exe")
    {
        // Only a plain exe name in the folder that was updated is started.
        if (Path.GetFileName(start) != start || !start.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) start = "Cueflow.exe";
        var log = Path.Combine(UpdatesFolder, "apply.log");
        void Write(string s) { try { File.AppendAllText(log, $"{DateTime.Now:O} {s}{Environment.NewLine}"); } catch { } }
        Write($"apply {from} → {to} (waiting for {pid})");
        try { using var p = Process.GetProcessById(pid); p.WaitForExit(30_000); } catch (ArgumentException) { }

        var backup = Path.Combine(UpdatesFolder, "backup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        var copied = new List<string>();
        try
        {
            foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(from, file);
                var target = Path.Combine(to, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                if (File.Exists(target))
                {
                    var b = Path.Combine(backup, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(b)!);
                    Retry(() => File.Copy(target, b, overwrite: true));
                }
                Retry(() => File.Copy(file, target, overwrite: true));
                copied.Add(rel);
            }
            Write($"copied {copied.Count} files");
        }
        catch (Exception ex)
        {
            Write($"failed: {ex.Message}; rolling back");
            foreach (var rel in copied)
            {
                var b = Path.Combine(backup, rel);
                try
                {
                    if (File.Exists(b)) File.Copy(b, Path.Combine(to, rel), overwrite: true);
                    else File.Delete(Path.Combine(to, rel));
                }
                catch { }
            }
        }
        Restart(Path.Combine(to, start), to, Write);
        return 0;
    }

    /// <summary>
    /// Starts the updated app as the owner runs it. This copy may run as administrator (asked for to write under
    /// Program Files), and a program it starts would too: the browser bridge and drag and drop from Explorer would not
    /// reach it. Explorer starts the app for it then, with the owner's ordinary rights.
    /// </summary>
    private static void Restart(string exe, string dir, Action<string> write)
    {
        if (IsElevated())
        {
            try
            {
                using var shell = Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"))
                {
                    UseShellExecute = false,
                    ArgumentList = { exe },
                });
                write("restarted through Explorer (this copy runs as administrator)");
                return;
            }
            catch (Exception ex) { write($"restart through Explorer failed: {ex.Message}; starting it directly"); }
        }
        try { Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = dir, ArgumentList = { "--updated" } }); }
        catch (Exception ex) { write($"restart failed: {ex.Message}"); }
    }

    private static bool IsElevated()
    {
        try
        {
            using var id = System.Security.Principal.WindowsIdentity.GetCurrent();
            return new System.Security.Principal.WindowsPrincipal(id).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }
        catch { return false; }
    }

    private static void Retry(Action a)
    {
        for (int i = 0; ; i++)
        {
            try { a(); return; }
            catch (IOException) when (i < 40) { Thread.Sleep(250); }
            catch (UnauthorizedAccessException) when (i < 40) { Thread.Sleep(250); }
        }
    }
}
