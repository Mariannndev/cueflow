using System.Runtime.InteropServices;
using WinKeys = System.Windows.Forms.Keys;

namespace Cueflow.Core;

/// <summary>
/// Keys that work in any app. Each action has a default (Ctrl+Alt+…) the owner can change or clear in the settings;
/// a key another app already holds is skipped and reported in <see cref="Taken"/>.
/// </summary>
internal sealed class Hotkeys : System.Windows.Forms.NativeWindow, IDisposable
{
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mods, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);

    private const int WM_HOTKEY = 0x0312;
    private const uint MOD_ALT = 1, MOD_CONTROL = 2, MOD_SHIFT = 4, MOD_WIN = 8, MOD_NOREPEAT = 0x4000;

    public enum Do { Like, Next, Previous, PlayPause, Lyrics, Karaoke, Stage, VolumeUp, VolumeDown }

    public static readonly IReadOnlyDictionary<Do, string> Defaults = new Dictionary<Do, string>
    {
        [Do.PlayPause] = "Ctrl+Alt+Space", [Do.Next] = "Ctrl+Alt+Right", [Do.Previous] = "Ctrl+Alt+Left", [Do.Like] = "Ctrl+Alt+L",
        [Do.Lyrics] = "Ctrl+Alt+T", [Do.Karaoke] = "Ctrl+Alt+K", [Do.Stage] = "Ctrl+Alt+S", [Do.VolumeUp] = "", [Do.VolumeDown] = "",
    };

    /// <summary>The one instance, so the settings can let go of the keys while a new one is being pressed.</summary>
    public static Hotkeys? Current { get; private set; }

    private readonly List<(int Id, Do Action)> _held = new();
    private string _applied = "";
    private bool _on, _paused;
    private IReadOnlyDictionary<string, string> _map = new Dictionary<string, string>();

    public Hotkeys()
    {
        CreateHandle(new System.Windows.Forms.CreateParams());
        Current = this;
    }

    public event Action<Do>? Pressed;

    /// <summary>The combinations another app holds (shown in the settings).</summary>
    public IReadOnlyList<string> Taken { get; private set; } = Array.Empty<string>();

    public event Action? TakenChanged;

    /// <summary>The combination for <paramref name="action"/>: the owner's own, or the default. "" = none.</summary>
    public static string For(Do action, IReadOnlyDictionary<string, string>? map) =>
        map is not null && map.TryGetValue(action.ToString(), out var own) ? own ?? "" : Defaults[action];

    public void Apply(bool on, IReadOnlyDictionary<string, string>? map)
    {
        _on = on;
        _map = map ?? new Dictionary<string, string>();
        Register();
    }

    /// <summary>While the settings wait for a new combination, Windows must pass every key to them.</summary>
    public void Pause(bool paused)
    {
        _paused = paused;
        Register();
    }

    private void Register()
    {
        var wanted = _on && !_paused ? Enum.GetValues<Do>().Select(a => (a, For(a, _map))).Where(x => x.Item2.Length > 0).ToList() : new();
        var signature = string.Join("|", wanted.Select(x => $"{x.a}={x.Item2}"));
        if (signature == _applied) return;
        foreach (var (id, _) in _held) UnregisterHotKey(Handle, id);
        _held.Clear();
        _applied = signature;
        var missed = new List<string>();
        int next = 1;
        foreach (var (action, combo) in wanted)
        {
            if (Parse(combo) is not { } k) continue;
            if (RegisterHotKey(Handle, next, k.Mods | MOD_NOREPEAT, k.Key)) _held.Add((next++, action));
            else missed.Add(combo);
        }
        if (missed.Count > 0) Log.Info($"Hotkeys: taken by another app: {string.Join(", ", missed)}");
        if (!_paused)
        {
            Taken = missed;
            TakenChanged?.Invoke();
        }
    }

    /// <summary>"Ctrl+Alt+Right" → modifiers and virtual key; null when it is not a usable combination.</summary>
    public static (uint Mods, uint Key)? Parse(string combo)
    {
        uint mods = 0;
        WinKeys? key = null;
        foreach (var part in combo.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            switch (part.ToLowerInvariant())
            {
                case "ctrl": mods |= MOD_CONTROL; break;
                case "alt": mods |= MOD_ALT; break;
                case "shift": mods |= MOD_SHIFT; break;
                case "win": mods |= MOD_WIN; break;
                default:
                    if (key is not null || !Enum.TryParse<WinKeys>(part, ignoreCase: true, out var k)) return null;
                    key = k;
                    break;
            }
        }
        if (key is not { } found || !Allowed(mods, found)) return null;
        return (mods, (uint)found);
    }

    /// <summary>A key alone would steal it from every app: only F-keys and media keys may go without Ctrl, Alt or Win.</summary>
    public static bool Allowed(uint mods, WinKeys key) =>
        (mods & (MOD_CONTROL | MOD_ALT | MOD_WIN)) != 0 || key is >= WinKeys.F1 and <= WinKeys.F24 || key is >= WinKeys.VolumeMute and <= WinKeys.MediaPlayPause;

    protected override void WndProc(ref System.Windows.Forms.Message m)
    {
        if (m.Msg == WM_HOTKEY && (int)m.WParam is var id)
            foreach (var (held, action) in _held)
                if (held == id) { Pressed?.Invoke(action); break; }
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        _on = false;
        Register();
        DestroyHandle();
        if (Current == this) Current = null;
    }
}
