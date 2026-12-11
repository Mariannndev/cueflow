using System.Diagnostics;
using System.Runtime.InteropServices;
using Cueflow.Core;

namespace Cueflow.Integrations;

/// <summary>A desktop music app Cueflow can start / hand URIs to.</summary>
internal sealed record MusicApp(
    string Id,
    string Name,
    string? ClassicExeRelativeToAppData,  // e.g. Spotify\Spotify.exe under %APPDATA%
    string? PackageFamily,                // Microsoft Store / MSIX package family
    string? PackageAppId,                 // the "!App" part of the AUMID
    string StoreProductId,
    string[] ProcessNames);

/// <summary>
/// Finds, starts and talks to desktop music apps without ever pulling their window to the front.
/// Handles the classic installer and the Microsoft Store (MSIX) builds, and user profiles with
/// non-Latin names (all paths go through Unicode APIs; nothing relies on 8.3 / ANSI paths).
/// </summary>
internal static class AppLauncher
{
    public static readonly MusicApp Spotify = new(
        "spotify", "Spotify", @"Spotify\Spotify.exe",
        "SpotifyAB.SpotifyMusic_zpdnekdrzrea0", "Spotify", "9NCBCSZSJRSB", new[] { "Spotify" });

    public static readonly MusicApp AppleMusic = new(
        "applemusic", "Apple Music", null,
        "AppleInc.AppleMusicWin_nzyj5cx40ttqa", "App", "9PFHDD62MXS1", new[] { "AppleMusic", "AMPLibraryAgent" });

    public static readonly MusicApp[] All = { Spotify, AppleMusic };

    public enum Flavor { None, Classic, Store }

    public static (Flavor Flavor, string? Path) Detect(MusicApp app)
    {
        if (app.ClassicExeRelativeToAppData is { } rel)
        {
            var exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), rel);
            if (File.Exists(exe)) return (Flavor.Classic, exe);
            var local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps", Path.GetFileName(rel));
            if (File.Exists(local) && app.PackageFamily is null) return (Flavor.Classic, local);
        }

        if (app.PackageFamily is { } family)
        {
            try
            {
                var pm = new Windows.Management.Deployment.PackageManager();
                if (pm.FindPackagesForUser(string.Empty, family).Any())
                    return (Flavor.Store, $@"shell:AppsFolder\{family}!{app.PackageAppId}");
            }
            catch (Exception ex)
            {
                Log.Warn($"Package lookup for {app.Name} failed: {ex.Message}");
            }
        }
        return (Flavor.None, null);
    }

    public static bool IsInstalled(MusicApp app) => Detect(app).Flavor != Flavor.None;

    public static bool IsRunning(MusicApp app) =>
        app.ProcessNames.Any(n => Process.GetProcessesByName(n).Length > 0);

    /// <summary>Starts the app minimized and without activation. Returns false if it is not installed.</summary>
    public static bool Launch(MusicApp app)
    {
        var (flavor, path) = Detect(app);
        if (flavor == Flavor.None || path is null) return false;
        var args = app == Spotify ? "--minimized" : null;
        using var guard = new FocusGuard(app.ProcessNames);
        return ShellOpen(path, args, SW_SHOWMINNOACTIVE);
    }

    /// <summary>Hands a URI (spotify:track:…) to the registered app in the background.</summary>
    public static bool OpenUri(string uri, MusicApp owner)
    {
        using var guard = new FocusGuard(owner.ProcessNames);
        return ShellOpen(uri, null, SW_SHOWNOACTIVATE);
    }

    /// <summary>App missing: open its Microsoft Store page instead of a file dialog / Explorer.</summary>
    public static void OpenStorePage(MusicApp app) =>
        ShellOpen($"ms-windows-store://pdp/?ProductId={app.StoreProductId}", null, SW_SHOWNORMAL);

    // ---------- shell ----------

    private const int SW_SHOWNORMAL = 1, SW_SHOWMINNOACTIVE = 7, SW_SHOWNOACTIVATE = 4;
    private const uint SEE_MASK_NOASYNC = 0x100, SEE_MASK_FLAG_NO_UI = 0x400;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHELLEXECUTEINFO
    {
        public int cbSize;
        public uint fMask;
        public IntPtr hwnd;
        public string? lpVerb;
        public string lpFile;
        public string? lpParameters;
        public string? lpDirectory;
        public int nShow;
        public IntPtr hInstApp;
        public IntPtr lpIDList;
        public string? lpClass;
        public IntPtr hkeyClass;
        public uint dwHotKey;
        public IntPtr hIcon;
        public IntPtr hProcess;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool ShellExecuteEx(ref SHELLEXECUTEINFO info);

    private static bool ShellOpen(string file, string? args, int show)
    {
        var info = new SHELLEXECUTEINFO
        {
            cbSize = Marshal.SizeOf<SHELLEXECUTEINFO>(),
            fMask = SEE_MASK_NOASYNC | SEE_MASK_FLAG_NO_UI,
            lpVerb = "open",
            lpFile = file,
            lpParameters = args,
            nShow = show,
        };
        bool ok = ShellExecuteEx(ref info);
        if (!ok) Log.Warn($"ShellExecuteEx({file}) failed: {Marshal.GetLastWin32Error()}");
        return ok;
    }
}

/// <summary>
/// Some apps bring their own window forward when they receive a URI or start, whatever show flag we pass.
/// For a few seconds after we hand something to such an app, if one of its windows grabs the foreground,
/// it is minimized without activation, which gives the focus back to the window the user was in.
/// </summary>
internal sealed class FocusGuard : IDisposable
{
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr hwnd, int cmd);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);

    private const int SW_SHOWMINNOACTIVE = 7;
    private readonly IntPtr _previous = GetForegroundWindow();
    private readonly string[] _processes;

    public FocusGuard(string[] processes) => _processes = processes;

    public void Dispose()
    {
        if (_previous == IntPtr.Zero) return;
        var previous = _previous;
        var names = _processes;
        _ = Task.Run(async () =>
        {
            var until = DateTime.UtcNow.AddSeconds(6);
            while (DateTime.UtcNow < until)
            {
                await Task.Delay(100);
                var fg = GetForegroundWindow();
                if (fg == IntPtr.Zero || fg == previous) continue;
                GetWindowThreadProcessId(fg, out var pid);
                string name;
                try { name = Process.GetProcessById((int)pid).ProcessName; } catch { continue; }
                if (!names.Any(n => n.Equals(name, StringComparison.OrdinalIgnoreCase))) return; // user moved on
                ShowWindowAsync(fg, SW_SHOWMINNOACTIVE);
                SetForegroundWindow(previous);
                Log.Info($"Focus guard: sent {name} back to the background");
                return;
            }
        });
    }
}
