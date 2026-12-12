using System.Text.Json.Nodes;
using System.Windows.Threading;
using Cueflow.Media;

namespace Cueflow.Stage;

/// <summary>The stage's sleep timer. It runs on its own clock, so it keeps going with the stage hidden.</summary>
internal sealed partial class StageController
{
    private SleepTimer? _sleep;
    private readonly DispatcherTimer _sleepTick = new() { Interval = TimeSpan.FromMilliseconds(500) };

    private void OnSleepCommand(JsonObject m)
    {
        if (_sleep is null)
        {
            _sleep = new SleepTimer(
                () => new SleepTimer.Sound(_trackKey ?? "", _media.State == PlayState.Playing, _media.Position.TotalSeconds, _media.Duration.TotalSeconds),
                () => { _queues.Playing.HoldAtEnd(); _playback.Run(_media.PauseAsync); },
                Level);
            _sleepTick.Tick += (_, _) => Core.Safe.Run("Sleep timer", () =>
            {
                _sleep.Step(DateTime.UtcNow);
                if (_sleep.Choice == 0) _sleepTick.Stop();
                PushState();
            });
        }
        if (m["minutes"] is JsonValue v && v.TryGetValue<int>(out var minutes))
        {
            _sleep.Set(minutes, DateTime.UtcNow);
            if (_sleep.Choice == 0) _sleepTick.Stop(); else _sleepTick.Start();
        }
        PushState();
    }

    // The fade turns only the players down: the saved volume is not touched.
    private void Level(double share)
    {
        var volume = (float)((_playback.Volume ?? 1) * Math.Clamp(share, 0, 1));
        _media.Local.Volume = volume;
        _ = _media.Web?.SetVolumeAsync(volume);
    }
}
