namespace Cueflow.Media;

/// <summary>Pauses the music after a while or at the end of the track, turning it down over the last
/// seconds. <see cref="Step"/> is called a couple of times a second.</summary>
internal sealed class SleepTimer
{
    private const double Fade = 10;
    // The queue moves on by itself 1.2 s before a track's end: the pause comes a little earlier, so it is first.
    private const double EndEarly = 2;

    public sealed record Sound(string Song, bool Playing, double Position, double Duration);

    private readonly Func<Sound> _sound;
    private readonly Action _pause;
    private readonly Action<double> _level; // 1 = the owner's own volume
    private DateTime _until;
    private bool _atEnd, _faded;
    private string _song = "";
    private double _left = double.MaxValue;

    public SleepTimer(Func<Sound> sound, Action pause, Action<double> level) => (_sound, _pause, _level) = (sound, pause, level);

    /// <summary>Minutes asked for, -1 for "end of track", 0 when off.</summary>
    public int Choice { get; private set; }

    public void Set(int choice, DateTime now)
    {
        Restore();
        Choice = choice < 0 ? -1 : Math.Min(choice, 24 * 60);
        _atEnd = Choice < 0;
        _until = now.AddMinutes(Math.Max(0, Choice));
        _song = _sound().Song;
        _left = double.MaxValue;
    }

    /// <summary>Seconds until the pause; -1 while waiting for the track's end, null when off.</summary>
    public int? Left(DateTime now) => Choice == 0 ? null : _atEnd ? -1 : (int)Math.Ceiling(Math.Max(0, (_until - now).TotalSeconds));

    public void Step(DateTime now)
    {
        if (Choice == 0) return;
        var s = _sound();
        double left;
        if (_atEnd)
        {
            // A new song right after the old one ran out: that was the end. A skip by hand just moves the target.
            if (s.Song != _song)
            {
                if (_left < 4) { Stop(); return; }
                _song = s.Song;
            }
            left = s.Duration > 0 ? s.Duration - s.Position : double.MaxValue;
            _left = left;
            if (left <= EndEarly) { Stop(); return; }
        }
        else
        {
            left = (_until - now).TotalSeconds;
            if (left <= 0) { Stop(); return; }
        }
        if (left < Fade && s.Playing) { _faded = true; _level(left / Fade); }
        else Restore();
    }

    private void Stop()
    {
        Choice = 0;
        if (_sound().Playing) _pause();
        Restore();
    }

    private void Restore()
    {
        if (!_faded) return;
        _faded = false;
        _level(1);
    }
}
