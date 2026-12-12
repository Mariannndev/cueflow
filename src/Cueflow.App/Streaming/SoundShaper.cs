using System.Text.Json;
using Cueflow.Core;

namespace Cueflow.Streaming;

/// <summary>
/// Shapes the volume of the playing web player: the same loudness for every track and service (each track is measured
/// once while it plays, then remembered), and a smooth fade out at a track's end and in at the next one's start.
/// Pages can only be made quieter, so loud tracks are brought down to the level of ordinary ones.
/// </summary>
internal sealed class SoundShaper
{
    // Mean square of a typical master at full volume (≈ -20 dBFS RMS); quieter tracks stay as they are.
    private const double Target = 0.01;
    private const double MinGain = 0.3;

    private readonly string _path = Path.Combine(AppFolders.Data, "loudness.json");
    private readonly Dictionary<string, double> _known;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 100 };
    private readonly Func<WebPlayerSession?> _active;
    private readonly Func<double> _userVolume;
    private DateTime _saveAt = DateTime.MaxValue;

    private string? _key;
    private double _gain = 1, _want = 1, _sent = -1, _sum;
    private int _n;
    private DateTimeOffset _measuredAt;

    public SoundShaper(Func<WebPlayerSession?> active, Func<double> userVolume)
    {
        _active = active;
        _userVolume = userVolume;
        try { _known = JsonSerializer.Deserialize<Dictionary<string, double>>(File.ReadAllText(_path)) ?? new(); }
        catch { _known = new(); }
        _timer.Tick += (_, _) => Core.Safe.Run("Sound tick", () => Shape());
        _timer.Start();
    }

    /// <summary>Mean square of what Windows plays since the last call (-1: unknown).</summary>
    public Func<double>? TakeEnergy { get; set; }

    /// <summary>Sound effects are on: what plays now says nothing about the track's own loudness.</summary>
    public Func<bool>? Colored { get; set; }

    /// <summary>Bring every track to the same loudness.</summary>
    public bool Level { get; set; } = true;

    /// <summary>Length of the fade between tracks; 0: none.</summary>
    public double FadeSeconds { get; set; } = 5;

    /// <summary>The volume a page should have now (the owner's volume, the track's gain, the fade).</summary>
    public double VolumeFor(WebPlayerSession s) => s == _active() ? Math.Clamp(_userVolume() * _gain * Fade(s), 0, 1) : _userVolume();

    /// <summary>Send the volume again at the next tick (the owner moved the slider).</summary>
    public void Refresh() => _sent = -1;

    private static string KeyOf(WebPlayerSession s) => s.Service.Id + "|" + s.Artist.ToLowerInvariant() + "|" + s.Title.ToLowerInvariant();

    private double Fade(WebPlayerSession s)
    {
        double f = FadeSeconds;
        if (f <= 0 || s.Duration < f * 4) return 1;
        double pos = s.Position + (s.Playing ? (DateTimeOffset.Now - s.Stamp).TotalSeconds * s.Rate : 0);
        // In: from half volume, easing out over at least 1.5 s, so the start never sounds like a jump up.
        double t = Math.Clamp(pos / Math.Max(1.5, f * 0.6), 0, 1);
        double fadeIn = 0.5 + 0.5 * (1 - (1 - t) * (1 - t));
        double fadeOut = (s.Duration - pos) / f;
        return Math.Clamp(Math.Min(fadeIn, fadeOut), 0.04, 1);
    }

    private void Shape()
    {
        if (DateTime.UtcNow > _saveAt) Save();
        var s = _active();
        if (s is not { Playing: true } || s.Title.Length == 0) return;
        var key = KeyOf(s);
        if (key != _key) Start(s, key);
        double pos = s.Position + (DateTimeOffset.Now - s.Stamp).TotalSeconds * s.Rate;
        double fade = Fade(s);
        if (Level && Colored?.Invoke() != true) Measure(key, pos, fade);
        _gain += (_want - _gain) * 0.06; // changes of gain glide over a couple of seconds
        double v = Math.Clamp(_userVolume() * _gain * fade, 0, 1);
        if (Math.Abs(v - _sent) < 0.004) return;
        _sent = v;
        s.Send("volume", v);
    }

    private void Start(WebPlayerSession s, string key)
    {
        _key = key;
        _sum = 0;
        _n = 0;
        TakeEnergy?.Invoke();
        _measuredAt = DateTimeOffset.Now;
        _want = Level ? GainFor(key, s.Service.Id) : 1;
        _gain = _want; // a new track starts at its own level, not gliding from the last one
        _sent = -1;
    }

    /// <summary>Gain remembered for the track; for a new one, the usual gain of its service.</summary>
    private double GainFor(string key, string service)
    {
        if (_known.TryGetValue(key, out var level)) return Gain(level);
        var same = _known.Where(k => k.Key.StartsWith(service + "|", StringComparison.Ordinal)).Select(k => Gain(k.Value)).ToList();
        return same.Count >= 3 ? same.Average() : 1;
    }

    private static double Gain(double level) => level <= 0 ? 1 : Math.Clamp(Math.Sqrt(Target / level), MinGain, 1);

    private void Measure(string key, double pos, double fade)
    {
        if (_known.ContainsKey(key) || DateTimeOffset.Now - _measuredAt < TimeSpan.FromSeconds(1)) return;
        _measuredAt = DateTimeOffset.Now;
        double energy = TakeEnergy?.Invoke() ?? -1;
        // The middle of the song, at full fade, with something audible: the page's own volume is taken back out.
        double applied = _userVolume() * _gain * fade;
        if (pos < 8 || pos > 60 || fade < 0.999 || applied < 0.05 || energy < 1e-6) return;
        _sum += energy / (applied * applied);
        if (++_n < 20) return;
        double level = _sum / _n;
        _known[key] = level;
        _want = Gain(level);
        _saveAt = DateTime.UtcNow.AddSeconds(30);
        Log.Info($"Loudness: '{key}' level {10 * Math.Log10(level):0.0} dB, gain {_want:0.00}");
    }

    public void Save()
    {
        _saveAt = DateTime.MaxValue;
        try { File.WriteAllText(_path, JsonSerializer.Serialize(_known)); }
        catch (Exception ex) { Log.Warn($"Loudness: save failed: {ex.Message}"); }
    }

    public void Stop()
    {
        _timer.Stop();
        Save();
    }
}
