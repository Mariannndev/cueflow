using System.Runtime.InteropServices;

namespace Cueflow.Core;

/// <summary>Battery / Energy saver detection for Optimized Mode.</summary>
internal static class PowerSaver
{
    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus;       // 0 = battery, 1 = AC, 255 = unknown
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;   // 1 = Energy saver on
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);

    /// <summary>True when running on battery or with Windows Energy saver on.</summary>
    public static bool IsConstrained()
    {
        if (!GetSystemPowerStatus(out var s))
            return false;
        return s.ACLineStatus == 0 || s.SystemStatusFlag == 1;
    }

    public static bool ShouldOptimize(AppConfig config) => config.GameMode || config.OptimizedMode switch
    {
        "on" => true,
        "off" => false,
        _ => IsConstrained(),
    };
}
