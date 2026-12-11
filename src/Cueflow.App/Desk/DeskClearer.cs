using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Cueflow.Core;

namespace Cueflow.Desk;

/// <summary>
/// "Clear your desk" (moon button): hides every other app window, leaving the wallpaper, the Cueflow
/// player and lyrics. A second press brings the same windows back, in their old order.
/// Each window is first cloaked (DWMWA_CLOAK: instant, no minimize animation, keeps its size and state);
/// DWM refuses that for windows of other processes (E_ACCESSDENIED, verified on Windows 11 26200), so
/// those fall back to minimizing without activation. Once a refusal is seen, cloaking is not retried.
/// </summary>
internal sealed class DeskClearer
{
    private readonly List<(IntPtr Hwnd, bool Cloaked)> _hidden = new();
    private static bool _cloakDenied;
    private static readonly HashSet<string> ShellClasses = new(StringComparer.Ordinal)
    {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Windows.UI.Core.CoreWindow",
        "NotifyIconOverflowWindow", "TopLevelWindowForOverflowXamlIsland", "XamlExplorerHostIslandWindow",
    };

    public bool Active => _hidden.Count > 0;

    /// <summary>Tests only: limit to these process ids.</summary>
    internal Func<uint, bool>? ProcessFilter { get; set; }

    public event EventHandler? Changed;

    public void Toggle()
    {
        if (Active) Restore();
        else Clear();
    }

    public void Clear()
    {
        var own = Environment.ProcessId;
        var list = new List<IntPtr>();
        EnumWindows((h, _) =>
        {
            if (IsCandidate(h, own) && (ProcessFilter is null || (GetWindowThreadProcessId(h, out uint p) != 0 && ProcessFilter(p)))) list.Add(h);
            return true;
        }, IntPtr.Zero);
        if (list.Count == 0) return;

        int cloaked = 0;
        var hidden = new List<(IntPtr, bool)>(list.Count);
        foreach (var h in list)
        {
            bool c = TryCloak(h, true);
            if (c) cloaked++;
            else ShowWindowAsync(h, SW_SHOWMINNOACTIVE);
            hidden.Add((h, c));
        }
        lock (_hidden) _hidden.AddRange(hidden);   // top of the z-order first
        Log.Info($"Clear desk: {cloaked} window(s) cloaked, {list.Count - cloaked} minimized");
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Uncloaks / restores the windows hidden by <see cref="Clear"/> (also run on exit via ShutdownGuard).</summary>
    public void Restore()
    {
        (IntPtr Hwnd, bool Cloaked)[] list;
        lock (_hidden) { list = _hidden.ToArray(); _hidden.Clear(); }
        if (list.Length == 0) return;
        // Bottom first so the old top window ends on top; only that one is activated.
        for (int i = list.Length - 1; i >= 0; i--)
        {
            var (h, cloaked) = list[i];
            if (!IsWindow(h)) continue;
            if (cloaked) { TryCloak(h, false); continue; }
            if (!IsIconic(h)) continue;
            ShowWindowAsync(h, i == 0 ? SW_RESTORE : SW_SHOWNOACTIVATE);
        }
        Log.Info($"Clear desk: {list.Length} window(s) restored");
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static bool TryCloak(IntPtr h, bool cloak)
    {
        if (cloak && _cloakDenied) return false;
        int v = cloak ? 1 : 0;
        int hr = DwmSetWindowAttribute(h, DWMWA_CLOAK, ref v, 4);
        if (hr == 0) return true;
        if (cloak && !_cloakDenied)
        {
            _cloakDenied = true;
            Log.Info($"Clear desk: DWMWA_CLOAK refused for other apps (0x{hr:X8}), minimizing instead");
        }
        return false;
    }

    private static bool IsCandidate(IntPtr h, int ownPid)
    {
        if (!IsWindowVisible(h) || IsIconic(h)) return false;
        if (GetWindow(h, GW_OWNER) != IntPtr.Zero) return false;
        long ex = GetWindowLongPtr(h, GWL_EXSTYLE).ToInt64();
        if ((ex & WS_EX_TOOLWINDOW) != 0 && (ex & WS_EX_APPWINDOW) == 0) return false;
        if ((ex & WS_EX_NOACTIVATE) != 0) return false;
        long style = GetWindowLongPtr(h, GWL_STYLE).ToInt64();
        if ((style & WS_MINIMIZEBOX) == 0 && (style & WS_CAPTION) != WS_CAPTION) return false;
        if (DwmGetWindowAttribute(h, DWMWA_CLOAKED, out int cloaked, 4) == 0 && cloaked != 0) return false;
        GetWindowThreadProcessId(h, out uint pid);
        if (pid == ownPid) return false;
        var cls = new StringBuilder(128);
        GetClassName(h, cls, 128);
        if (ShellClasses.Contains(cls.ToString())) return false;
        return GetWindowTextLength(h) > 0;
    }

    private delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc proc, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32.dll")] private static extern IntPtr GetWindowLongPtr(IntPtr h, int index);
    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr h, int cmd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
    [DllImport("user32.dll")] private static extern int GetWindowTextLength(IntPtr h);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);

    private const uint GW_OWNER = 4;
    private const int GWL_STYLE = -16, GWL_EXSTYLE = -20;
    private const long WS_EX_TOOLWINDOW = 0x80, WS_EX_APPWINDOW = 0x40000, WS_EX_NOACTIVATE = 0x08000000;
    private const long WS_CAPTION = 0x00C00000, WS_MINIMIZEBOX = 0x00020000;
    private const int DWMWA_CLOAK = 13, DWMWA_CLOAKED = 14;
    private const int SW_SHOWMINNOACTIVE = 7, SW_SHOWNOACTIVATE = 4, SW_RESTORE = 9;
}
