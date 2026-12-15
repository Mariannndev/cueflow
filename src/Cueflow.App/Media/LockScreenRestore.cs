using Microsoft.Win32;
using Cueflow.Core;
using WinLockScreen = Windows.System.UserProfile.LockScreen;

namespace Cueflow.Media;

/// <summary>
/// Versions up to 0.6.4 showed the cover of what plays as the lock screen's picture. If one of them ended without
/// putting the owner's own picture (or Windows Spotlight) back, this does it at the next start. Nothing else is touched.
/// </summary>
internal static class LockScreenRestore
{
    private const string SpotlightKey = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";

    public static async Task RunAsync()
    {
        var note = AppFolders.In("lockscreen", "before.txt");
        try
        {
            if (!File.Exists(note)) return;
            var before = File.ReadAllLines(note);
            if (before.FirstOrDefault() == "spotlight")
            {
                using var k = Registry.CurrentUser.CreateSubKey(SpotlightKey);
                k.SetValue("RotatingLockScreenEnabled", 1, RegistryValueKind.DWord);
                k.SetValue("RotatingLockScreenOverlayEnabled", 1, RegistryValueKind.DWord);
            }
            else if (before.FirstOrDefault() == "picture" && before.Length > 1 && File.Exists(before[1]))
            {
                var file = await Windows.Storage.StorageFile.GetFileFromPathAsync(before[1]);
                await WinLockScreen.SetImageFileAsync(file);
            }
            File.Delete(note);
            Log.Info($"Lock screen picture: the one before is back ({before.FirstOrDefault()})");
        }
        catch (Exception ex) { Log.Warn($"Lock screen picture: can't put back the one before: {ex.Message}"); }
    }
}
