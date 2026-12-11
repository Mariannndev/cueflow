using System.Runtime.InteropServices;

namespace Cueflow.Core;

/// <summary>
/// Keys that work in any app: Ctrl+Alt+L like, Ctrl+Alt+→ / ← next / previous, Ctrl+Alt+Space play/pause,
/// Ctrl+Alt+T lyrics, Ctrl+Alt+K lyrics on the whole screen, Ctrl+Alt+S the stage. A key another app already holds is skipped.
/// </summary>
internal sealed class Hotkeys : System.Windows.Forms.NativeWindow, IDisposable
{
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mods, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);

    private const int WM_HOTKEY = 0x0312;
    private const uint MOD_ALT = 1, MOD_CONTROL = 2, MOD_NOREPEAT = 0x4000;

    public enum Do { Like, Next, Previous, PlayPause, Lyrics, Karaoke, Stage }

    private static readonly (Do Action, uint Key, string Name)[] Keys =
    {
        (Do.Like, 0x4C, "L"), (Do.Next, 0x27, "Right"), (Do.Previous, 0x25, "Left"), (Do.PlayPause, 0x20, "Space"),
        (Do.Lyrics, 0x54, "T"), (Do.Karaoke, 0x4B, "K"), (Do.Stage, 0x53, "S"),
    };

    private readonly List<int> _held = new();

    public Hotkeys() => CreateHandle(new System.Windows.Forms.CreateParams());

    public event System.Action<Do>? Pressed;

    public void Enable(bool on)
    {
        if (on == (_held.Count > 0)) return;
        if (!on)
        {
            foreach (var id in _held) UnregisterHotKey(Handle, id);
            _held.Clear();
            return;
        }
        var missed = new List<string>();
        for (int i = 0; i < Keys.Length; i++)
        {
            if (RegisterHotKey(Handle, i + 1, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, Keys[i].Key)) _held.Add(i + 1);
            else missed.Add("Ctrl+Alt+" + Keys[i].Name);
        }
        if (missed.Count > 0) Log.Info($"Hotkeys: taken by another app: {string.Join(", ", missed)}");
    }

    protected override void WndProc(ref System.Windows.Forms.Message m)
    {
        if (m.Msg == WM_HOTKEY && (int)m.WParam is var id and > 0 && id <= Keys.Length) Pressed?.Invoke(Keys[id - 1].Action);
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        Enable(false);
        DestroyHandle();
    }
}
