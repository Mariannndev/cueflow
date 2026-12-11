using Windows.Media;
using Windows.Storage.Streams;

namespace Cueflow.Media;

/// <summary>
/// Cueflow's own entry in Windows' media controls: the lock screen (Win+L), the volume flyout and quick settings show
/// the cover, title and artist of what Cueflow plays and its play/pause, next and back buttons work there.
/// No app may draw over the lock screen itself; this is the place Windows gives a player.
/// </summary>
internal sealed class LockScreenPlayer : IDisposable
{
    /// <summary>Cueflow's own session as other apps see it; MediaHub must not take it for another player.</summary>
    public static bool IsOwn(string? id) => id is not null && (id.Contains("Cueflow", StringComparison.OrdinalIgnoreCase));

    private readonly MediaHub _media;
    private readonly Playback _playback;
    private readonly System.Windows.Forms.Form _anchor = new() { ShowInTaskbar = false, Opacity = 0, FormBorderStyle = System.Windows.Forms.FormBorderStyle.None };
    private readonly System.Windows.Forms.Timer _timeline = new() { Interval = 5000 };
    private readonly SynchronizationContext _ui;
    private SystemMediaTransportControls? _smtc;
    private string? _key;
    private bool _on;

    public LockScreenPlayer(MediaHub media, Playback playback)
    {
        _media = media;
        _playback = playback;
        _ui = SynchronizationContext.Current ?? new System.Windows.Forms.WindowsFormsSynchronizationContext();
        _timeline.Tick += (_, _) => Core.Safe.Run("Lock screen timeline", Timeline);
        _media.Changed += (_, _) => Core.Safe.Run("Lock screen", Update);
    }

    public void Enable(bool on)
    {
        if (on == _on) return;
        _on = on;
        try
        {
            if (on)
            {
                // The controls belong to a window: an invisible one that is never shown does.
                _smtc ??= SystemMediaTransportControlsInterop.GetForWindow(_anchor.Handle);
                _smtc.IsPlayEnabled = _smtc.IsPauseEnabled = _smtc.IsNextEnabled = _smtc.IsPreviousEnabled = true;
                _smtc.ButtonPressed += OnButton;
                _smtc.IsEnabled = true;
                _key = null;
                Update();
                _timeline.Start();
            }
            else if (_smtc is not null)
            {
                _timeline.Stop();
                _smtc.ButtonPressed -= OnButton;
                _smtc.DisplayUpdater.ClearAll();
                _smtc.DisplayUpdater.Update();
                _smtc.IsEnabled = false;
            }
        }
        catch (Exception ex) { Core.Log.Warn($"Lock screen player: {ex.Message}"); }
    }

    private void OnButton(SystemMediaTransportControls sender, SystemMediaTransportControlsButtonPressedEventArgs e)
    {
        // Pressed on Windows' own thread: the player is driven from the window's thread.
        var button = e.Button;
        _ui.Post(_ => Core.Safe.Run("Lock screen button", () =>
        {
            switch (button)
            {
                case SystemMediaTransportControlsButton.Play when _media.State != PlayState.Playing:
                case SystemMediaTransportControlsButton.Pause when _media.State == PlayState.Playing:
                    _playback.PlayPause(); break;
                case SystemMediaTransportControlsButton.Next: _playback.Next(); break;
                case SystemMediaTransportControlsButton.Previous: _playback.Previous(); break;
            }
        }), null);
    }

    private void Update()
    {
        if (!_on || _smtc is null) return;
        var t = _media.Track;
        _smtc.PlaybackStatus = t is null ? MediaPlaybackStatus.Closed
            : _media.State switch { PlayState.Playing => MediaPlaybackStatus.Playing, PlayState.Paused => MediaPlaybackStatus.Paused, _ => MediaPlaybackStatus.Stopped };
        var key = t is null ? null : t.Key + (t.CoverBytes is { Length: > 0 } ? "|art" : "");
        if (key != _key)
        {
            _key = key;
            var d = _smtc.DisplayUpdater;
            d.ClearAll();
            if (t is not null)
            {
                d.Type = MediaPlaybackType.Music;
                d.MusicProperties.Title = t.Title;
                d.MusicProperties.Artist = t.Artist;
                d.MusicProperties.AlbumTitle = t.Album;
                // Read straight from the bytes: copying them into a WinRT stream first blocked the UI thread.
                if (t.CoverBytes is { Length: > 0 } art) d.Thumbnail = RandomAccessStreamReference.CreateFromStream(new MemoryStream(art, writable: false).AsRandomAccessStream());
            }
            d.Update();
        }
        Timeline();
    }

    private void Timeline()
    {
        if (!_on || _smtc is null || _media.Track is null) return;
        var dur = _media.Duration;
        if (dur <= TimeSpan.Zero) return;
        _smtc.UpdateTimelineProperties(new SystemMediaTransportControlsTimelineProperties
        {
            StartTime = TimeSpan.Zero, MinSeekTime = TimeSpan.Zero, EndTime = dur, MaxSeekTime = dur,
            Position = TimeSpan.FromTicks(Math.Clamp(_media.Position.Ticks, 0, dur.Ticks)),
        });
    }

    public void Dispose()
    {
        Enable(false);
        _timeline.Dispose();
        _anchor.Dispose();
    }
}
