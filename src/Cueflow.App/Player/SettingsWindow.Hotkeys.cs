using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Cueflow.Core;

namespace Cueflow.Player;

/// <summary>The settings' own key combinations: a button per action; click it and press the new combination.</summary>
internal sealed partial class SettingsWindow
{
    private void BuildHotkeys(StackPanel root)
    {
        root.Children.Add(StageStyle.SectionHeading(Loc.T("hotkeys.title")));
        var c = _config.Current;
        var rows = new List<UIElement>
        {
            StageStyle.ToggleRow(Loc.T("general.hotkeys"), c.GlobalHotkeys, v => { _config.Current.GlobalHotkeys = v; Changed(rebuild: false); }),
        };
        var buttons = new Dictionary<Hotkeys.Do, Button>();
        Button? waiting = null;

        string Shown(string combo) => combo.Length == 0 ? Loc.T("hotkeys.none") : combo.Replace("Right", "→").Replace("Left", "←").Replace("Up", "↑").Replace("Down", "↓");

        void Refresh()
        {
            foreach (var (action, b) in buttons)
                if (b != waiting) b.Content = Shown(Hotkeys.For(action, _config.Current.HotkeyMap));
        }

        void Stop()
        {
            if (waiting is null) return;
            waiting = null;
            Hotkeys.Current?.Pause(false);
            Refresh();
        }

        void Set(Hotkeys.Do action, string combo)
        {
            var map = new Dictionary<string, string>(_config.Current.HotkeyMap);
            // One combination does one thing: the action that had it lets it go.
            if (combo.Length > 0)
                foreach (var other in Enum.GetValues<Hotkeys.Do>())
                    if (other != action && string.Equals(Hotkeys.For(other, map), combo, StringComparison.OrdinalIgnoreCase)) map[other.ToString()] = "";
            map[action.ToString()] = combo;
            _config.Current.HotkeyMap = map;
            Changed(rebuild: false);
        }

        foreach (var action in Enum.GetValues<Hotkeys.Do>())
        {
            var b = StageStyle.QuietButton("");
            b.MinWidth = 150;
            b.Focusable = true;
            var a = action;
            b.Click += (_, _) =>
            {
                if (waiting == b) { Stop(); return; }
                Stop();
                waiting = b;
                b.Content = Loc.T("hotkeys.press");
                Hotkeys.Current?.Pause(true);
                b.Focus();
            };
            b.LostKeyboardFocus += (_, _) => { if (waiting == b) Stop(); };
            b.PreviewKeyDown += (_, e) =>
            {
                if (waiting != b) return;
                e.Handled = true;
                var key = e.Key == Key.System ? e.SystemKey : e.Key;
                if (key == Key.Escape) { Stop(); return; }
                if (key is Key.Back or Key.Delete) { Stop(); Set(a, ""); return; }
                if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
                var mods = Keyboard.Modifiers;
                bool win = Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin);
                var winKey = (System.Windows.Forms.Keys)KeyInterop.VirtualKeyFromKey(key);
                var parts = new List<string>();
                if (mods.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
                if (mods.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
                if (mods.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
                if (win) parts.Add("Win");
                parts.Add(winKey.ToString());
                var combo = string.Join("+", parts);
                if (Hotkeys.Parse(combo) is null) { b.Content = Loc.T("hotkeys.needMod"); return; }
                Stop();
                Set(a, combo);
            };
            buttons[action] = b;
            rows.Add(StageStyle.Row(Loc.T("hotkeys.do." + action.ToString().ToLowerInvariant()), b));
        }

        var taken = StageStyle.MutedNote("", new Thickness(16, 0, 16, 12));
        void ShowTaken()
        {
            var list = Hotkeys.Current?.Taken ?? Array.Empty<string>();
            taken.Text = list.Count == 0 ? "" : Loc.T("hotkeys.taken", string.Join(", ", list.Select(Shown)));
            taken.Visibility = list.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        }
        if (Hotkeys.Current is { } hk)
        {
            void OnTaken() => Dispatcher.BeginInvoke(ShowTaken);
            hk.TakenChanged += OnTaken;
            Closed += (_, _) => { hk.TakenChanged -= OnTaken; Stop(); };
        }
        ShowTaken();

        var reset = StageStyle.QuietButton(Loc.T("hotkeys.reset"), () =>
        {
            Stop();
            _config.Current.HotkeyMap = new Dictionary<string, string>();
            Changed(rebuild: false);
            Refresh();
        });
        rows.Add(StageStyle.Row(Loc.T("hotkeys.resetLabel"), reset));
        rows.Add(taken);
        root.Children.Add(StageStyle.RowsCard(rows.ToArray()));
        root.Children.Add(StageStyle.MutedNote(Loc.T("hotkeys.hint")));
        EventHandler onChanged = (_, _) => Dispatcher.BeginInvoke(() => { Refresh(); ShowTaken(); });
        _config.Changed += onChanged;
        Closed += (_, _) => _config.Changed -= onChanged;
        Refresh();
    }
}
