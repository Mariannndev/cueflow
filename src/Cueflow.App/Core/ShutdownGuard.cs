using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Cueflow.Core;

/// <summary>
/// One place that guarantees cleanup runs exactly once, whatever ends the process:
/// normal exit, Windows logoff/shutdown (WM_ENDSESSION via SystemEvents),
/// unhandled managed exceptions, or a native crash (SetUnhandledExceptionFilter).
/// Later modules register here, e.g. the DSP module restores every app's session volume.
/// </summary>
internal static class ShutdownGuard
{
    private static readonly List<(string Name, Action Action)> Cleanups = new();
    private static int _ran;

    // Keep the delegate rooted so the GC never collects it while native code holds it.
    private static TopLevelExceptionFilter? _nativeFilter;

    private delegate int TopLevelExceptionFilter(IntPtr exceptionInfo);

    [DllImport("kernel32.dll")]
    private static extern IntPtr SetUnhandledExceptionFilter(TopLevelExceptionFilter filter);

    private const int EXCEPTION_CONTINUE_SEARCH = 0;

    public static void Register(string name, Action action)
    {
        lock (Cleanups) Cleanups.Add((name, action));
    }

    public static void Install()
    {
        Application.ApplicationExit += (_, _) => RunCleanup("ApplicationExit");
        AppDomain.CurrentDomain.ProcessExit += (_, _) => RunCleanup("ProcessExit");

        // Only when the session really ends (WM_ENDSESSION): "ending" (WM_QUERYENDSESSION) is a question that another
        // app or the owner can still answer with "no", and a cleanup run then would leave this app half shut down.
        SystemEvents.SessionEnded += (_, e) => RunCleanup($"SessionEnded ({e.Reason})");

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
        {
            Log.Error("Unhandled UI exception", e.Exception);
            RunCleanup("ThreadException");
            Environment.Exit(1);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            Log.Error("Unhandled exception", e.ExceptionObject as Exception);
            RunCleanup("UnhandledException");
        };

        _nativeFilter = _ =>
        {
            try { RunCleanup("native crash"); } catch { /* best effort */ }
            return EXCEPTION_CONTINUE_SEARCH;
        };
        SetUnhandledExceptionFilter(_nativeFilter);
    }

    public static void RunCleanup(string reason)
    {
        if (Interlocked.Exchange(ref _ran, 1) != 0)
            return;

        Log.Info($"Cleanup ({reason})");
        (string Name, Action Action)[] items;
        lock (Cleanups) items = Cleanups.ToArray();

        // Reverse order: last registered (most dependent) first.
        for (int i = items.Length - 1; i >= 0; i--)
        {
            try { items[i].Action(); }
            catch (Exception ex) { Log.Error($"Cleanup step '{items[i].Name}' failed", ex); }
        }
    }
}
