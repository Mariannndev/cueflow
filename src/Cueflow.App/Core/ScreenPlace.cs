using System.Windows;

namespace Cueflow.Core;

/// <summary>
/// Whether a saved window place is still on a screen. A monitor that was unplugged, or one of another size, would
/// otherwise open the window where nobody can reach it; the corners of all screens together are not enough for that.
/// </summary>
internal static class ScreenPlace
{
    /// <summary>True when the window's top strip (where it is grabbed) lies, at least 120 × 24 of it, on a monitor's work area.</summary>
    public static bool Seen(double left, double top, double width, double height)
    {
        if (!double.IsFinite(left) || !double.IsFinite(top)) return false;
        double scale = Scale();
        var strip = new System.Drawing.Rectangle((int)(left * scale), (int)(top * scale), (int)(Math.Max(width, 1) * scale), (int)(32 * scale));
        foreach (var s in System.Windows.Forms.Screen.AllScreens)
        {
            var hit = System.Drawing.Rectangle.Intersect(s.WorkingArea, strip);
            if (hit.Width >= 120 * scale && hit.Height >= 24 * scale) return true;
        }
        return false;
    }

    /// <summary>Device pixels per WPF unit on the main screen.</summary>
    public static double Scale()
    {
        try { return GetDpiForSystem() / 96.0; } catch { return 1; }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern uint GetDpiForSystem();
}
