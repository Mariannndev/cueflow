using System.Diagnostics;
using System.Runtime.InteropServices;
using Cueflow.Core;

namespace Cueflow.Audio;

/// <summary>
/// Per-app output device ("App volume and device preferences" in Windows Settings), through the
/// undocumented Windows.Media.Internal.AudioPolicyConfig factory that Settings itself uses.
/// Called through the raw vtable: .NET 8 has no built-in IInspectable / HSTRING marshalling.
/// </summary>
internal static unsafe class AudioRouting
{
    private const int eRender = 0;
    private const int eConsole = 0, eMultimedia = 1;

    // IUnknown (3) + IInspectable (3) + 19 methods we never call.
    private const int SlotSet = 25, SlotGet = 26;

    [DllImport("combase.dll", PreserveSig = true)]
    private static extern int RoGetActivationFactory(IntPtr activatableClassId, in Guid iid, out IntPtr factory);

    [DllImport("combase.dll", PreserveSig = true, CharSet = CharSet.Unicode)]
    private static extern int WindowsCreateString(string? sourceString, int length, out IntPtr hstring);

    [DllImport("combase.dll", PreserveSig = true)]
    private static extern int WindowsDeleteString(IntPtr hstring);

    [DllImport("combase.dll", PreserveSig = true)]
    private static extern char* WindowsGetStringRawBuffer(IntPtr hstring, out uint length);

    private static IntPtr _factory;
    private static readonly object Gate = new();

    private static IntPtr Factory()
    {
        lock (Gate)
        {
            if (_factory != IntPtr.Zero) return _factory;
            var iid = Environment.OSVersion.Version.Build >= 21390
                ? new Guid("ab3d4648-e242-459f-b02f-541c70306324")
                : new Guid("2a59116d-6c4f-45e0-a74f-707e3fef9258");
            const string cls = "Windows.Media.Internal.AudioPolicyConfig";
            Marshal.ThrowExceptionForHR(WindowsCreateString(cls, cls.Length, out var h));
            try { Marshal.ThrowExceptionForHR(RoGetActivationFactory(h, iid, out _factory)); }
            finally { WindowsDeleteString(h); }
            return _factory;
        }
    }

    private static IntPtr Slot(IntPtr obj, int slot) => (*(IntPtr**)obj)[slot];

    /// <summary>MMDevice id ("{0.0.0.00000000}.{guid}") → the interface path the policy expects.</summary>
    private static string DevicePath(string mmDeviceId) => $@"\\?\SWD#MMDEVAPI#{mmDeviceId}#{{e6327cad-dcec-4949-ae8a-991e976a79d2}}";

    /// <summary>Sends one process to a render device; null = back to the Windows default. Only processes with an audio session are accepted (else ArgumentException).</summary>
    public static void SetProcess(int pid, string? mmDeviceId)
    {
        var f = Factory();
        IntPtr h = IntPtr.Zero;
        if (mmDeviceId is not null)
        {
            var path = DevicePath(mmDeviceId);
            Marshal.ThrowExceptionForHR(WindowsCreateString(path, path.Length, out h));
        }
        try
        {
            var set = (delegate* unmanaged[Stdcall]<IntPtr, uint, int, int, IntPtr, int>)Slot(f, SlotSet);
            Marshal.ThrowExceptionForHR(set(f, (uint)pid, eRender, eMultimedia, h));
            Marshal.ThrowExceptionForHR(set(f, (uint)pid, eRender, eConsole, h));
        }
        finally { if (h != IntPtr.Zero) WindowsDeleteString(h); }
    }

    /// <summary>The device a process is pinned to (interface path), or null when it follows the default.</summary>
    public static string? GetProcess(int pid)
    {
        var f = Factory();
        var get = (delegate* unmanaged[Stdcall]<IntPtr, uint, int, int, IntPtr*, int>)Slot(f, SlotGet);
        IntPtr h;
        int hr = get(f, (uint)pid, eRender, eMultimedia, &h);
        if (hr < 0 || h == IntPtr.Zero) return null;
        try
        {
            var p = WindowsGetStringRawBuffer(h, out uint len);
            return len == 0 ? null : new string(p, 0, (int)len);
        }
        finally { WindowsDeleteString(h); }
    }

    public static int[] Pids(string processName)
    {
        try
        {
            var ps = Process.GetProcessesByName(processName);
            var ids = ps.Select(p => p.Id).ToArray();
            foreach (var p in ps) p.Dispose();
            return ids;
        }
        catch { return Array.Empty<int>(); }
    }

    /// <summary>Routes every running process of an app; returns how many were routed.</summary>
    public static int RouteApp(string processName, string mmDeviceId)
    {
        int n = 0;
        foreach (var pid in Pids(processName))
        {
            try { SetProcess(pid, mmDeviceId); n++; }
            catch (ArgumentException) { }   // helper processes without an audio session
            catch (Exception ex) { Log.Warn($"Route {processName}({pid}): {ex.Message}"); }
        }
        return n;
    }

    /// <summary>Back to the default device. False when the app is not running (the setting is per app, so it is retried later).</summary>
    public static bool ResetApp(string processName)
    {
        var pids = Pids(processName);
        if (pids.Length == 0) return false;
        bool ok = false;
        foreach (var pid in pids)
        {
            try { SetProcess(pid, null); ok = true; }
            catch (ArgumentException) { }
            catch (Exception ex) { Log.Warn($"Reset route {processName}({pid}): {ex.Message}"); }
        }
        if (ok) Log.Info($"Routing: {processName} back to the default output");
        return ok;
    }
}
