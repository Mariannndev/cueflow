using System.Runtime.InteropServices;

namespace Cueflow.Light;

/// <summary>A display in physical pixels (the process is Per-Monitor-V2 DPI aware).</summary>
internal sealed record MonitorInfo(IntPtr Handle, string DeviceName, int Left, int Top, int Width, int Height, uint Dpi, bool IsPrimary)
{
    public float Scale => Dpi / 96f;

    /// <summary>e.g. "Display 2 — 3840 × 2160 @ 150 % (primary)".</summary>
    public string Label
    {
        get
        {
            var num = new string(DeviceName.Where(char.IsDigit).ToArray());
            return $"Display {num} — {Width} × {Height} @ {Dpi * 100 / 96} %{(IsPrimary ? " ★" : "")}";
        }
    }
}

internal static class Monitors
{
    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MONITORINFOEX
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
    }

    private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdc, ref RECT rect, IntPtr data);

    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc proc, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFOEX info);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr hMonitor, int type, out uint dpiX, out uint dpiY);

    private const uint MONITORINFOF_PRIMARY = 1;

    /// <summary>
    /// All monitors with their real resolution (e.g. 3840 × 2160 for a 4K panel at 150 %), primary first.
    /// </summary>
    public static List<MonitorInfo> Enumerate()
    {
        var list = new List<MonitorInfo>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr h, IntPtr _, ref RECT _, IntPtr _) =>
        {
            var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>(), szDevice = "" };
            if (GetMonitorInfo(h, ref mi))
            {
                uint dpi = 96;
                try { if (GetDpiForMonitor(h, 0, out var dx, out _) == 0) dpi = dx; } catch { }
                var r = mi.rcMonitor;
                list.Add(new MonitorInfo(h, mi.szDevice, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, dpi,
                    (mi.dwFlags & MONITORINFOF_PRIMARY) != 0));
            }
            return true;
        }, IntPtr.Zero);
        return list.OrderByDescending(m => m.IsPrimary).ThenBy(m => m.Left).ToList();
    }
}
