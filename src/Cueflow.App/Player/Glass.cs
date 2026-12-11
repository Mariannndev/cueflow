using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Cueflow.Player;

/// <summary>Frosted-glass backdrop and desktop-layer placement for WPF windows.</summary>
internal static class Glass
{
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS m);
    [DllImport("user32.dll")] private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttribData data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string cls, string? name);

    [StructLayout(LayoutKind.Sequential)] private struct MARGINS { public int L, R, T, B; }
    [StructLayout(LayoutKind.Sequential)] private struct AccentPolicy { public int State, Flags, Gradient, Anim; }
    [StructLayout(LayoutKind.Sequential)] private struct WindowCompositionAttribData { public int Attr; public IntPtr Data; public int Size; }

    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWA_SYSTEMBACKDROP_TYPE = 38;
    private const int DWMSBT_TRANSIENTWINDOW = 3; // acrylic
    private const int DWMWCP_ROUND = 2;
    private const int WCA_ACCENT_POLICY = 19;
    private const int ACCENT_ENABLE_BLURBEHIND = 3;

    public static bool IsWin11Backdrop => Environment.OSVersion.Version.Build >= 22621;

    /// <summary>
    /// Windows 11 22H2+: system acrylic backdrop with rounded corners.
    /// Windows 10: DWM blur-behind (acrylic accent is avoided there: it lags while dragging).
    /// </summary>
    public static void Apply(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        var src = HwndSource.FromHwnd(hwnd);
        if (src?.CompositionTarget is not null)
            src.CompositionTarget.BackgroundColor = System.Windows.Media.Colors.Transparent;

        int on = 1;
        DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref on, 4);
        int round = DWMWCP_ROUND;
        DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, 4);

        if (IsWin11Backdrop)
        {
            var m = new MARGINS { L = -1, R = -1, T = -1, B = -1 };
            DwmExtendFrameIntoClientArea(hwnd, ref m);
            int type = DWMSBT_TRANSIENTWINDOW;
            DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref type, 4);
        }
        else
        {
            var accent = new AccentPolicy { State = ACCENT_ENABLE_BLURBEHIND };
            int size = Marshal.SizeOf(accent);
            var ptr = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(accent, ptr, false);
                var data = new WindowCompositionAttribData { Attr = WCA_ACCENT_POLICY, Data = ptr, Size = size };
                SetWindowCompositionAttribute(hwnd, ref data);
            }
            finally { Marshal.FreeHGlobal(ptr); }
        }
    }

    private const int DWMWA_BORDER_COLOR = 34;
    private const int DWMSBT_NONE = 1;
    private const int DWMWCP_DONOTROUND = 1;
    private const int DWMWA_NCRENDERING_POLICY = 2;
    private const int DWMNCRP_DISABLED = 1, DWMNCRP_ENABLED = 2;

    /// <summary>
    /// <paramref name="own"/>: the window draws its own liquid glass edge to edge (no system acrylic, no Windows
    /// corner rounding, border or shadow; pixels outside the glass stay transparent). Otherwise back to <see cref="Apply"/>.
    /// </summary>
    public static void UseOwnGlass(Window window, bool own)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;
        if (!own)
        {
            int nc = DWMNCRP_ENABLED;
            DwmSetWindowAttribute(hwnd, DWMWA_NCRENDERING_POLICY, ref nc, 4);
            int border = unchecked((int)0xFFFFFFFF); // DWMWA_COLOR_DEFAULT
            DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref border, 4);
            Apply(window);
            return;
        }
        var m = new MARGINS { L = -1, R = -1, T = -1, B = -1 };
        DwmExtendFrameIntoClientArea(hwnd, ref m);
        if (IsWin11Backdrop)
        {
            int type = DWMSBT_NONE;
            DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref type, 4);
        }
        else
        {
            var accent = new AccentPolicy { State = 0 };
            int size = Marshal.SizeOf(accent);
            var ptr = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(accent, ptr, false);
                var data = new WindowCompositionAttribData { Attr = WCA_ACCENT_POLICY, Data = ptr, Size = size };
                SetWindowCompositionAttribute(hwnd, ref data);
            }
            finally { Marshal.FreeHGlobal(ptr); }
        }
        int none = DWMWCP_DONOTROUND;
        DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref none, 4);
        int noBorder = unchecked((int)0xFFFFFFFE); // DWMWA_COLOR_NONE
        DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref noBorder, 4);
    }

    /// <summary>The shell's desktop window (wallpaper + icons host).</summary>
    public static IntPtr DesktopWindow => FindWindow("Progman", null);
}

/// <summary>
/// Keeps a window on the desktop layer: owned by Progman (so Win+D / "Show desktop" leaves it visible
/// and it can never sink under the wallpaper, including Wallpaper Engine's layer) and pinned to the
/// bottom of the z-order, so clicking it never pops it over other apps and nothing flickers.
/// </summary>
internal sealed class DesktopLayer
{
    [StructLayout(LayoutKind.Sequential)]
    private struct WINDOWPOS { public IntPtr hwnd, hwndInsertAfter; public int x, y, cx, cy; public uint flags; }

    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

    private const int WM_WINDOWPOSCHANGING = 0x46;
    private const uint SWP_NOZORDER = 0x4, SWP_NOMOVE = 0x2, SWP_NOSIZE = 0x1, SWP_NOACTIVATE = 0x10;
    private const int GWLP_HWNDPARENT = -8;
    private static readonly IntPtr HWND_BOTTOM = new(1);

    private readonly Window _window;
    private IntPtr _hwnd;
    private string _mode = "normal";

    public DesktopLayer(Window window) => _window = window;

    public void Attach()
    {
        _hwnd = new WindowInteropHelper(_window).Handle;
        HwndSource.FromHwnd(_hwnd)?.AddHook(Hook);
    }

    public void SetMode(string mode)
    {
        _mode = mode;
        _window.Topmost = mode == "top";
        if (_hwnd == IntPtr.Zero) return;

        SetWindowLongPtr(_hwnd, GWLP_HWNDPARENT, mode == "desktop" ? Glass.DesktopWindow : IntPtr.Zero);
        if (mode == "desktop")
            SetWindowPos(_hwnd, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_WINDOWPOSCHANGING && _mode == "desktop")
        {
            var pos = Marshal.PtrToStructure<WINDOWPOS>(lParam);
            pos.hwndInsertAfter = HWND_BOTTOM;
            pos.flags &= ~SWP_NOZORDER;
            Marshal.StructureToPtr(pos, lParam, false);
        }
        return IntPtr.Zero;
    }
}
