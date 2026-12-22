using System.Runtime.InteropServices;

namespace Cueflow.Core;

/// <summary>How much of the computer's memory nobody uses right now.</summary>
internal static class FreeMemory
{
    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint Length, Load;
        public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX status);

    /// <summary>In GB; 0 when Windows does not tell.</summary>
    public static double Gigabytes
    {
        get
        {
            var s = new MEMORYSTATUSEX { Length = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
            return GlobalMemoryStatusEx(ref s) ? s.AvailPhys / 1073741824.0 : 0;
        }
    }
}
