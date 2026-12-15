using Cueflow.Core;
using NAudio.Wave;

namespace Cueflow.Audio.Dsp;

/// <summary>
/// Owns the effect settings (persisted in config.json → "Effects") and hands immutable snapshots to every
/// <see cref="EffectsProcessor"/>. Presets are plain settings: picking one fills the controls, touching a
/// control afterwards turns the preset into "custom".
/// </summary>
internal sealed class EffectsEngine
{
    public static readonly string[] Presets = { "off", "nightcore", "slowed", "8d", "bass", "echo", "underwater", "radio", "karaoke" };

    private readonly ConfigStore? _config;
    private volatile EffectsSettings _current;
    private int _version;
    private Timer? _saveTimer;

    public EffectsEngine(ConfigStore config)
    {
        _config = config;
        _current = config.Current.Effects.Clone();
    }

    /// <summary>Detached engine (offline rendering, tests): nothing is saved.</summary>
    public EffectsEngine(EffectsSettings settings)
    {
        _current = settings.Clone();
        _current.Normalize();
    }

    /// <summary>Presets that do something when only the speed can be changed (protected sound).</summary>
    public static bool WorksProtected(string preset) => preset is "off" or "nightcore" or "slowed";

    public EffectsSettings Current => _current;
    public int Version => Volatile.Read(ref _version);

    public event EventHandler? Changed;

    /// <summary>Applies an edit to a copy, publishes it to the audio threads and saves it.</summary>
    public void Update(Action<EffectsSettings> edit, bool custom = true)
    {
        var next = _current.Clone();
        edit(next);
        if (custom && next.Preset != "off") next.Preset = "custom";
        Publish(next);
    }

    public void ApplyPreset(string preset)
    {
        var next = _current.Clone();
        Fill(next, preset);
        Publish(next);
    }

    /// <summary>config.json edited by hand / the settings window.</summary>
    public void Reload()
    {
        if (_config is null) return;
        _current = _config.Current.Effects.Clone();
        Interlocked.Increment(ref _version);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Publish(EffectsSettings next)
    {
        next.Normalize();
        _current = next;
        Interlocked.Increment(ref _version);
        if (_config is not null)
        {
            _config.Current.Effects = next.Clone();
            // Sliders publish many times a second: the audio follows at once, the file once things settle.
            _saveTimer ??= new Timer(_ => _config.Save());
            _saveTimer.Change(600, Timeout.Infinite);
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public static void Fill(EffectsSettings s, string preset)
    {
        s.Preset = preset;
        s.Eq = new float[10];
        s.Reverb = 0; s.Room = 0.7f; s.Speed = 1;
        s.EightD = false; s.EightDRate = 0.125f; s.Echo = 0; s.EchoMs = 320;
        s.Muffle = 0; s.Thin = 0; s.Warmth = 0; s.Width = 1; s.Karaoke = false; s.KeepPitch = false;
        s.Enabled = preset != "off";
        switch (preset)
        {
            case "nightcore":
                s.Speed = 1.25f;
                s.Eq = new float[] { 1, 1, 0, 0, 0, 0, 1, 2, 2, 1 };
                break;
            case "slowed":
                s.Speed = 0.82f;
                s.Reverb = 0.45f; s.Room = 0.85f;
                s.Eq = new float[] { 2, 2, 1, 0, 0, 0, -1, -2, -3, -4 };
                break;
            case "8d":
                s.EightD = true;
                s.Reverb = 0.3f; s.Room = 0.8f;
                break;
            case "bass":
                s.Eq = new float[] { 9, 7, 5, 2, 0, 0, 0, 0, 1, 1 };
                break;
            case "underwater":
                s.Muffle = 0.72f;
                s.Reverb = 0.35f; s.Room = 0.6f;
                break;
            case "radio":
                s.Thin = 0.55f; s.Muffle = 0.3f; s.Warmth = 0.5f; s.Width = 0;
                break;
            case "karaoke":
                s.Karaoke = true;
                break;
            case "echo":
                s.Echo = 0.45f; s.EchoMs = 340;
                s.Reverb = 0.12f;
                break;
        }
    }

    /// <summary>Wraps Cueflow's own playback: varispeed (speed) then the effects chain.</summary>
    public ISampleProvider Wrap(ISampleProvider source)
    {
        var f = source.WaveFormat;
        if (f.Channels == 1) source = new NAudio.Wave.SampleProviders.MonoToStereoSampleProvider(source);
        else if (f.Channels != 2) return source;
        return new EffectsSampleProvider(new VarispeedSampleProvider(source, this), new EffectsProcessor(this, f.SampleRate));
    }
}

/// <summary>Runs an <see cref="EffectsProcessor"/> over a stereo sample stream.</summary>
internal sealed class EffectsSampleProvider : ISampleProvider
{
    private readonly ISampleProvider _source;
    private readonly EffectsProcessor _fx;

    public EffectsSampleProvider(ISampleProvider source, EffectsProcessor fx)
    {
        _source = source;
        _fx = fx;
    }

    public WaveFormat WaveFormat => _source.WaveFormat;

    public int Read(float[] buffer, int offset, int count)
    {
        int n = _source.Read(buffer, offset, count);
        if (n > 0)
        {
            try { _fx.Process(buffer, offset, n - n % 2); }
            catch (Exception ex) { Log.Warn($"Effects: {ex.Message}"); }
        }
        return n;
    }
}

/// <summary>
/// Vinyl-style speed (pitch and tempo together): reads the source faster or slower with cubic interpolation.
/// At speed 1 it is a straight pass-through.
/// </summary>
internal sealed class VarispeedSampleProvider : ISampleProvider
{
    private readonly ISampleProvider _source;
    private readonly EffectsEngine _engine;
    private float[] _in = new float[8192];
    private int _inFrames;          // valid frames in _in
    private double _pos = 1;        // read position in frames (needs one frame of history)
    private bool _ended;

    public VarispeedSampleProvider(ISampleProvider source, EffectsEngine engine)
    {
        _source = source;
        _engine = engine;
    }

    public WaveFormat WaveFormat => _source.WaveFormat;

    public int Read(float[] buffer, int offset, int count)
    {
        var s = _engine.Current;
        float speed = s.Enabled ? s.Speed : 1;
        if (Math.Abs(speed - 1) < 0.001f)
        {
            // Straight through: hand out what is still buffered, then read the source directly.
            int buffered = Math.Max(0, _inFrames - (int)_pos);
            int copy = Math.Min(buffered, count / 2);
            if (copy > 0) Array.Copy(_in, (int)_pos * 2, buffer, offset, copy * 2);
            _pos += copy;
            if (copy == buffered) { _inFrames = 0; _pos = 1; }
            int rest = count - copy * 2;
            return copy * 2 + (rest > 0 ? Math.Max(0, _source.Read(buffer, offset + copy * 2, rest)) : 0);
        }

        int framesOut = count / 2;
        int produced = 0;
        while (produced < framesOut)
        {
            int i0 = (int)_pos;
            if (i0 + 2 >= _inFrames)
            {
                if (_ended || !Refill()) break;
                continue;
            }
            double t = _pos - i0;
            for (int ch = 0; ch < 2; ch++)
            {
                float y0 = _in[(i0 - 1) * 2 + ch], y1 = _in[i0 * 2 + ch], y2 = _in[(i0 + 1) * 2 + ch], y3 = _in[(i0 + 2) * 2 + ch];
                // Catmull-Rom.
                double a = -0.5 * y0 + 1.5 * y1 - 1.5 * y2 + 0.5 * y3;
                double b = y0 - 2.5 * y1 + 2 * y2 - 0.5 * y3;
                double c = -0.5 * y0 + 0.5 * y2;
                buffer[offset + produced * 2 + ch] = (float)(((a * t + b) * t + c) * t + y1);
            }
            produced++;
            _pos += speed;
        }
        return produced * 2;
    }

    private bool Refill()
    {
        // Keep the last 2 frames before the read position as history.
        int keepFrom = Math.Max(0, (int)_pos - 1);
        int keep = Math.Max(0, _inFrames - keepFrom);
        Array.Copy(_in, keepFrom * 2, _in, 0, keep * 2);
        _pos -= keepFrom;
        _inFrames = keep;
        if (_inFrames == 0)
        {
            // Fresh start: one silent frame of history.
            _in[0] = _in[1] = 0;
            _inFrames = 1;
            _pos = 1;
        }
        int want = (_in.Length / 2 - _inFrames) * 2;
        int got = _source.Read(_in, _inFrames * 2, want);
        if (got <= 0) { _ended = true; return false; }
        _inFrames += got / 2;
        return true;
    }
}
