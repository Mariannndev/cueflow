using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Cueflow.Core;

namespace Cueflow.Wallpaper;

/// <summary>
/// Finds (and asks Explorer to create) the WorkerW layer that sits between the wallpaper and the desktop
/// icons. Pre-24H2: a top-level WorkerW right after the window holding SHELLDLL_DefView.
/// Windows 11 24H2+: a WorkerW child of Progman.
/// </summary>
internal static class WorkerW
{
    private delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string? cls, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? cls, string? title);
    [DllImport("user32.dll")] private static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc proc, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }

    private const uint SMTO_NORMAL = 0;

    /// <summary>The window to parent the video under, or zero when the shell is not available.</summary>
    public static IntPtr Find()
    {
        var progman = FindWindow("Progman", null);
        if (progman == IntPtr.Zero) return IntPtr.Zero;

        // Ask Progman to spawn the WorkerW behind the icons (what the wallpaper slideshow uses).
        SendMessageTimeout(progman, 0x052C, new IntPtr(0xD), new IntPtr(1), SMTO_NORMAL, 1000, out _);
        SendMessageTimeout(progman, 0x052C, IntPtr.Zero, IntPtr.Zero, SMTO_NORMAL, 1000, out _);

        // 24H2+: WorkerW lives inside Progman, under SHELLDLL_DefView.
        var child = FindWindowEx(progman, IntPtr.Zero, "WorkerW", null);
        if (child != IntPtr.Zero) return child;

        IntPtr found = IntPtr.Zero;
        EnumWindows((top, _) =>
        {
            if (FindWindowEx(top, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
            {
                var w = FindWindowEx(IntPtr.Zero, top, "WorkerW", null);
                if (w != IntPtr.Zero) { found = w; return false; }
            }
            return true;
        }, IntPtr.Zero);
        if (found != IntPtr.Zero) return found;

        Log.Warn("WorkerW not found; falling back to Progman");
        return progman;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder sb, int max);
    [DllImport("user32.dll")] private static extern IntPtr GetParent(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);

    /// <summary>Diagnostics: "WorkerW(visible) in Progman".</summary>
    public static string Describe(IntPtr hwnd)
    {
        static string Cls(IntPtr h) { var sb = new StringBuilder(64); GetClassName(h, sb, 64); return sb.ToString(); }
        var parent = GetParent(hwnd);
        GetWindowRect(hwnd, out var r);
        return $"{Cls(hwnd)}({(IsWindowVisible(hwnd) ? "visible" : "hidden")} {r.Right - r.Left}x{r.Bottom - r.Top}) in {(parent == IntPtr.Zero ? "desktop" : Cls(parent))}";
    }

    /// <summary>Wallpaper Engine draws into the same layer; Cueflow stays out of its way when idle.</summary>
    public static bool IsWallpaperEngineRunning()
    {
        foreach (var name in new[] { "wallpaper64", "wallpaper32" })
        {
            var p = Process.GetProcessesByName(name);
            bool any = p.Length > 0;
            foreach (var x in p) x.Dispose();
            if (any) return true;
        }
        return false;
    }

    /// <summary>The user's static wallpaper file (for the cross-fade), if Windows exposes one.</summary>
    public static string? CurrentWallpaperPath()
    {
        var sb = new StringBuilder(520);
        if (SystemParametersInfo(0x0073 /* SPI_GETDESKWALLPAPER */, (uint)sb.Capacity, sb, 0) && File.Exists(sb.ToString()))
            return sb.ToString();
        var transcoded = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Microsoft", "Windows", "Themes", "TranscodedWallpaper");
        return File.Exists(transcoded) ? transcoded : null;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SystemParametersInfo(uint action, uint param, StringBuilder value, uint winIni);
}
