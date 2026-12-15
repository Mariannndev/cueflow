using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using Microsoft.Win32;

namespace Cueflow.Core;

/// <summary>Desktop and Start menu shortcuts, and starting with Windows.</summary>
internal static class WindowsIntegration
{
    public const string ShortcutName = "Cueflow.lnk";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValue = "Cueflow";

    private static readonly Guid FOLDERID_Desktop = new("B4BFCC3A-DB2C-424C-B029-7FE99A87C641");
    private static readonly Guid FOLDERID_Programs = new("A77F5D77-2E2B-44C3-A6A2-ABA601054A51");

    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);

    /// <summary>The real folder (also when Desktop was moved to another drive or into OneDrive).</summary>
    private static string KnownFolder(Guid id)
    {
        Marshal.ThrowExceptionForHR(SHGetKnownFolderPath(id, 0, IntPtr.Zero, out var p));
        try { return Marshal.PtrToStringUni(p)!; }
        finally { Marshal.FreeCoTaskMem(p); }
    }

    public static string ExePath => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "Cueflow.exe");

    public static string DesktopShortcutPath => Path.Combine(KnownFolder(FOLDERID_Desktop), ShortcutName);
    public static string StartMenuShortcutPath => Path.Combine(KnownFolder(FOLDERID_Programs), ShortcutName);

    /// <summary>Writes Cueflow.lnk to the desktop (and the Start menu, unless <paramref name="startMenu"/> is false).</summary>
    public static string CreateShortcuts(bool startMenu = true)
    {
        var desktop = DesktopShortcutPath;
        WriteShortcut(desktop);
        if (startMenu)
        {
            try { WriteShortcut(StartMenuShortcutPath); }
            catch (Exception ex) { Log.Warn($"Start menu shortcut: {ex.Message}"); }
        }
        Log.Info($"Shortcut created: {desktop}");
        return desktop;
    }

    private static void WriteShortcut(string path)
    {
        var exe = ExePath;
        var link = (IShellLinkW)new ShellLink();
        try
        {
            link.SetPath(exe);
            link.SetWorkingDirectory(Path.GetDirectoryName(exe)!);
            link.SetDescription("Cueflow");
            var ico = AppIcon.FilePath is { } themed && File.Exists(themed) ? themed : Path.Combine(AppContext.BaseDirectory, "cueflow.ico");
            link.SetIconLocation(File.Exists(ico) ? ico : exe, 0);
            ((IPersistFile)link).Save(path, true);
        }
        finally { Marshal.ReleaseComObject(link); }
    }

    /// <summary>
    /// Points Cueflow's existing shortcuts (desktop, Start menu, pinned to the taskbar) at this icon file.
    /// Only shortcuts that start this exe are touched; none is created.
    /// </summary>
    public static void SetShortcutIcons(string ico)
    {
        var pinned = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar", ShortcutName);
        foreach (var path in new[] { DesktopShortcutPath, StartMenuShortcutPath, pinned })
        {
            if (!File.Exists(path)) continue;
            var link = (IShellLinkW)new ShellLink();
            try
            {
                ((IPersistFile)link).Load(path, 2); // STGM_READWRITE
                var target = new StringBuilder(1024);
                link.GetPath(target, target.Capacity, IntPtr.Zero, 0);
                if (!string.Equals(Path.GetFileName(target.ToString()), Path.GetFileName(ExePath), StringComparison.OrdinalIgnoreCase)) continue;
                link.SetIconLocation(ico, 0);
                ((IPersistFile)link).Save(path, true);
            }
            catch (Exception ex) { Log.Warn($"Shortcut icon {Path.GetFileName(path)}: {ex.Message}"); }
            finally { Marshal.ReleaseComObject(link); }
        }
    }

    // Repair only existing, broken Cueflow shortcuts. An intentionally deleted shortcut stays deleted.
    public static void RepairShortcuts()
    {
        foreach (var path in new[] { DesktopShortcutPath, StartMenuShortcutPath })
        {
            if (!File.Exists(path)) continue;
            try
            {
                var link = (IShellLinkW)new ShellLink();
                try
                {
                    ((IPersistFile)link).Load(path, 0);
                    var target = new StringBuilder(2048);
                    link.GetPath(target, target.Capacity, IntPtr.Zero, 4);
                    var file = Path.GetFileName(target.ToString());
                    if (File.Exists(target.ToString()) ||
                        !(file.Equals("Cueflow.exe", StringComparison.OrdinalIgnoreCase) ||
                          (file.StartsWith("Cueflow-", StringComparison.OrdinalIgnoreCase) && file.EndsWith("-win-x64.exe", StringComparison.OrdinalIgnoreCase)))) continue;
                }
                finally { Marshal.ReleaseComObject(link); }
                WriteShortcut(path);
            }
            catch (Exception ex) { Log.Warn($"Shortcut repair: {ex.Message}"); }
        }
    }

    // ---------- start with Windows ----------

    public static bool StartsWithWindows
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(RunValue) is string v && v.Contains(Path.GetFileName(ExePath), StringComparison.OrdinalIgnoreCase);
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue(RunValue, $"\"{ExePath}\"");
            else key.DeleteValue(RunValue, false);
            Log.Info($"Start with Windows: {value}");
        }
    }

    /// <summary>After an update moved the exe, point the Run entry at it again.</summary>
    public static void RefreshAutostart()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            if (key?.GetValue(RunValue) is string v && !v.Contains(ExePath, StringComparison.OrdinalIgnoreCase))
                StartsWithWindows = true;
        }
        catch (Exception ex) { Log.Warn($"Autostart refresh: {ex.Message}"); }
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink { }

    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int cch, IntPtr findData, uint flags);
        void GetIDList(out IntPtr pidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int cch);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int cch);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int cch);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
        void GetHotkey(out short hotkey);
        void SetHotkey(short hotkey);
        void GetShowCmd(out int showCmd);
        void SetShowCmd(int showCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int cch, out int icon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int icon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
        void Resolve(IntPtr hwnd, uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }
}
