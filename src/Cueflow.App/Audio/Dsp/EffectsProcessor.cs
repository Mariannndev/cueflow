using Cueflow.Core;
using NAudio.Dsp;

namespace Cueflow.Audio.Dsp;

/// <summary>
/// The effects chain for one stereo stream at one sample rate:
/// stereo width / voice out → thin (high-pass) → muffle (low-pass) → warm drive → 10-band EQ → pitch shift → 8D rotation
/// → echo → reverb → soft limiter. The same order as the web players, so a preset sounds alike on both.
/// Parameters come from <see cref="EffectsEngine"/>; the processor picks up a new snapshot between blocks,
/// so the audio thread never takes a lock. Speed (vinyl-style) is applied by <see cref="VarispeedSampleProvider"/>.
/// </summary>
internal sealed class EffectsProcessor
{
    public static readonly float[] Bands = { 31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000 };

    private readonly EffectsEngine _engine;
    private readonly int _rate;
    private int _version = -1;
    private EffectsSettings _s = new();

    private readonly BiQuadFilter?[,] _eq = new BiQuadFilter?[10, 2];
    private bool _eqActive;

    private BiQuadFilter? _midBass, _thinL, _thinR, _muffleL, _muffleR;
    private float _drive, _driveNorm;

    private SmbPitchShifter? _pitchL, _pitchR;
    private float[] _monoL = Array.Empty<float>(), _monoR = Array.Empty<float>();

    private double _phase;
    private readonly float[] _itd = new float[256];
    private int _itdPos;
    private float _rearL, _rearR;

    private float[] _echoL = Array.Empty<float>(), _echoR = Array.Empty<float>();
    private int _echoPos;

    private readonly Freeverb _reverb;

    private readonly bool _live;

    /// <param name="live">A live stream (another app through the cable) cannot change speed: speed becomes pitch.</param>
    public EffectsProcessor(EffectsEngine engine, int sampleRate, bool live = false)
    {
        _engine = engine;
        _live = live;
        _rate = sampleRate;
        _reverb = new Freeverb(sampleRate);
    }

    /// <summary>True when the current settings change the sound (else callers may skip the call).</summary>
    public bool Active => _engine.Current.Enabled;

    /// <summary>Processes interleaved stereo samples in place.</summary>
    public void Process(float[] buffer, int offset, int count)
    {
        Sync();
        var s = _s;
        if (!s.Enabled) return;
        int frames = count / 2;
        if (frames == 0) return;

        // 1. Mid and side: the side scaled for width; for karaoke the middle (where the voice sits) goes, its bass stays.
        if (Math.Abs(s.Width - 1) > 0.01f || s.Karaoke)
        {
            float sideGain = s.Karaoke ? Math.Max(1, s.Width) * 1.4f : s.Width;
            for (int i = offset, end = offset + frames * 2; i < end; i += 2)
            {
                float mid = (buffer[i] + buffer[i + 1]) * 0.5f, side = (buffer[i] - buffer[i + 1]) * 0.5f * sideGain;
                if (s.Karaoke) mid = _midBass!.Transform(mid);
                buffer[i] = mid + side;
                buffer[i + 1] = mid - side;
            }
        }

        // 2. Thin radio sound (high-pass), muffled (low-pass), warm soft drive.
        if (_thinL is not null || _muffleL is not null || _drive > 0)
            for (int i = offset, end = offset + frames * 2; i < end; i += 2)
            {
                float l = buffer[i], r = buffer[i + 1];
                if (_thinL is not null) { l = _thinL.Transform(l); r = _thinR!.Transform(r); }
                if (_muffleL is not null) { l = _muffleL.Transform(l); r = _muffleR!.Transform(r); }
                if (_drive > 0) { l = MathF.Tanh(_drive * l) * _driveNorm; r = MathF.Tanh(_drive * r) * _driveNorm; }
                buffer[i] = l; buffer[i + 1] = r;
            }

        // 3. EQ.
        if (_eqActive)
            for (int i = offset, end = offset + frames * 2; i < end; i += 2)
            {
                float l = buffer[i], r = buffer[i + 1];
                for (int b = 0; b < 10; b++)
                {
                    var fl = _eq[b, 0];
                    if (fl is null) continue;
                    l = fl.Transform(l);
                    r = _eq[b, 1]!.Transform(r);
                }
                buffer[i] = l; buffer[i + 1] = r;
            }

        // 4. Pitch (tempo kept): phase vocoder per channel. Speed that keeps the pitch takes back what the speed raised;
        // a live stream cannot change speed, so there speed becomes pitch unless the pitch is to stay.
        float semis = s.Pitch + (_live ? (s.KeepPitch ? 0 : 12 * MathF.Log2(s.Speed)) : (s.KeepPitch ? -12 * MathF.Log2(s.Speed) : 0));
        if (Math.Abs(semis) > 0.05f)
        {
            if (_monoL.Length < frames) { _monoL = new float[frames]; _monoR = new float[frames]; }
            for (int f = 0; f < frames; f++) { _monoL[f] = buffer[offset + 2 * f]; _monoR[f] = buffer[offset + 2 * f + 1]; }
            _pitchL ??= new SmbPitchShifter();
            _pitchR ??= new SmbPitchShifter();
            float factor = MathF.Pow(2, semis / 12f);
            _pitchL.PitchShift(factor, frames, 2048, 4, _rate, _monoL);
            _pitchR.PitchShift(factor, frames, 2048, 4, _rate, _monoR);
            for (int f = 0; f < frames; f++) { buffer[offset + 2 * f] = _monoL[f]; buffer[offset + 2 * f + 1] = _monoR[f]; }
        }
        else { _pitchL = null; _pitchR = null; }

        // 5. 8D: the song circles the head. Equal-power pan + interaural delay + a darker sound from behind.
        if (s.EightD)
        {
            double step = 2 * Math.PI * s.EightDRate / _rate;
            float maxItd = 0.00065f * _rate;
            float rearCoef = MathF.Exp(-2 * MathF.PI * 3500f / _rate);
            for (int f = 0; f < frames; f++)
            {
                int i = offset + 2 * f;
                float mono = (buffer[i] + buffer[i + 1]) * 0.5f;
                float side = (buffer[i] - buffer[i + 1]) * 0.5f * 0.25f;
                _phase += step;
                if (_phase > 2 * Math.PI) _phase -= 2 * Math.PI;
                float x = (float)Math.Sin(_phase);   // −1 left … +1 right
                float z = (float)Math.Cos(_phase);   // +1 front … −1 behind
                float angle = (x + 1) * MathF.PI / 4;
                float gl = MathF.Cos(angle), gr = MathF.Sin(angle);

                // Far ear hears it a little later.
                _itd[_itdPos] = mono;
                float delay = MathF.Abs(x) * maxItd;
                float delayed = ReadDelay(_itd, _itdPos, delay);
                _itdPos = (_itdPos + 1) & 255;
                float l = (x > 0 ? delayed : mono) * gl;
                float r = (x < 0 ? delayed : mono) * gr;

                // Behind the head: low-pass blend and a touch quieter.
                float rear = Math.Clamp(-z, 0, 1);
                _rearL = l + rearCoef * (_rearL - l);
                _rearR = r + rearCoef * (_rearR - r);
                l = l + (_rearL - l) * rear * 0.6f;
                r = r + (_rearR - r) * rear * 0.6f;
                float level = 1.25f - 0.2f * rear;
                buffer[i] = l * level + side;
                buffer[i + 1] = r * level - side;
            }
        }

        // 6. Echo (ping-pong feedback delay).
        if (s.Echo > 0.01f)
        {
            int len = Math.Max(1, (int)(s.EchoMs / 1000f * _rate));
            if (_echoL.Length != len) { _echoL = new float[len]; _echoR = new float[len]; _echoPos = 0; }
            float fb = 0.25f + s.Echo * 0.35f, mix = s.Echo * 0.6f;
            for (int f = 0; f < frames; f++)
            {
                int i = offset + 2 * f;
                float dl = _echoL[_echoPos], dr = _echoR[_echoPos];
                _echoL[_echoPos] = buffer[i] + dr * fb;
                _echoR[_echoPos] = buffer[i + 1] + dl * fb;
                buffer[i] += dl * mix;
                buffer[i + 1] += dr * mix;
                if (++_echoPos >= len) _echoPos = 0;
            }
        }
        else if (_echoL.Length > 0) { _echoL = Array.Empty<float>(); _echoR = Array.Empty<float>(); }

        // 7. Reverb (8D adds a little space of its own).
        float wet = Math.Max(s.Reverb, s.EightD ? 0.18f : 0);
        if (wet > 0.01f) _reverb.Process(buffer, offset, frames, wet, s.Room);

        // 8. Soft limiter: boosts never clip.
        for (int i = offset, end = offset + frames * 2; i < end; i++)
        {
            float v = buffer[i];
            if (v > 0.8f) buffer[i] = 0.8f + 0.2f * MathF.Tanh((v - 0.8f) / 0.2f);
            else if (v < -0.8f) buffer[i] = -0.8f - 0.2f * MathF.Tanh((-v - 0.8f) / 0.2f);
        }
    }

    private static float ReadDelay(float[] line, int pos, float delay)
    {
        int d = (int)delay;
        float frac = delay - d;
        float a = line[(pos - d) & 255], b = line[(pos - d - 1) & 255];
        return a + (b - a) * frac;
    }

    private void Sync()
    {
        if (_version == _engine.Version) return;
        _version = _engine.Version;
        var s = _s = _engine.Current;
        float top = _rate * 0.45f;
        // Filters keep their state while only their setting moves, so a slider glides without clicks.
        _midBass ??= BiQuadFilter.LowPassFilter(_rate, 160, 0.707f);
        if (s.Thin > 0.01f)
        {
            float f = Math.Min(20 * MathF.Pow(70, s.Thin), top);
            if (_thinL is null) { _thinL = BiQuadFilter.HighPassFilter(_rate, f, 0.707f); _thinR = BiQuadFilter.HighPassFilter(_rate, f, 0.707f); }
            else { _thinL.SetHighPassFilter(_rate, f, 0.707f); _thinR!.SetHighPassFilter(_rate, f, 0.707f); }
        }
        else _thinL = _thinR = null;
        if (s.Muffle > 0.01f)
        {
            float f = Math.Min(18000 * MathF.Pow(0.02f, s.Muffle), top);
            if (_muffleL is null) { _muffleL = BiQuadFilter.LowPassFilter(_rate, f, 0.707f); _muffleR = BiQuadFilter.LowPassFilter(_rate, f, 0.707f); }
            else { _muffleL.SetLowPassFilter(_rate, f, 0.707f); _muffleR!.SetLowPassFilter(_rate, f, 0.707f); }
        }
        else _muffleL = _muffleR = null;
        _drive = s.Warmth > 0.01f ? s.Warmth * 4 : 0;
        _driveNorm = _drive > 0 ? 1 / MathF.Tanh(_drive) : 1;
        _eqActive = false;
        for (int b = 0; b < 10; b++)
        {
            float gain = s.Eq[b];
            float freq = Math.Min(Bands[b], _rate * 0.45f);
            if (Math.Abs(gain) < 0.05f) { _eq[b, 0] = _eq[b, 1] = null; continue; }
            _eqActive = true;
            for (int ch = 0; ch < 2; ch++)
            {
                // Shelves at the ends feel more natural than narrow peaks (NAudio can only retune peaks in place).
                if (b == 0) _eq[b, ch] = BiQuadFilter.LowShelf(_rate, freq * 2, 0.8f, gain);
                else if (b == 9) _eq[b, ch] = BiQuadFilter.HighShelf(_rate, freq * 0.6f, 0.8f, gain);
                else if (_eq[b, ch] is null) _eq[b, ch] = BiQuadFilter.PeakingEQ(_rate, freq, 1.1f, gain);
                else _eq[b, ch]!.SetPeakingEq(_rate, freq, 1.1f, gain);
            }
        }
    }
}

/// <summary>Freeverb (Jezar's public-domain design): 8 parallel combs + 4 allpasses per channel.</summary>
internal sealed class Freeverb
{
    private static readonly int[] CombTuning = { 1116, 1188, 1277, 1356, 1422, 1491, 1557, 1617 };
    private static readonly int[] AllpassTuning = { 556, 441, 341, 225 };
    private const int Spread = 23;

    private readonly Comb[] _combL, _combR;
    private readonly Allpass[] _apL, _apR;

    public Freeverb(int rate)
    {
        double k = rate / 44100.0;
        _combL = CombTuning.Select(t => new Comb((int)(t * k))).ToArray();
        _combR = CombTuning.Select(t => new Comb((int)((t + Spread) * k))).ToArray();
        _apL = AllpassTuning.Select(t => new Allpass((int)(t * k))).ToArray();
        _apR = AllpassTuning.Select(t => new Allpass((int)((t + Spread) * k))).ToArray();
    }

    public void Process(float[] buf, int offset, int frames, float wet, float room)
    {
        float feedback = 0.7f + room * 0.28f;
        const float damp = 0.4f;
        float dry = 1 - wet * 0.45f;
        float w = wet * 0.9f;
        for (int f = 0; f < frames; f++)
        {
            int i = offset + 2 * f;
            float input = (buf[i] + buf[i + 1]) * 0.015f;
            float l = 0, r = 0;
            for (int c = 0; c < 8; c++)
            {
                l += _combL[c].Process(input, feedback, damp);
                r += _combR[c].Process(input, feedback, damp);
            }
            for (int a = 0; a < 4; a++)
            {
                l = _apL[a].Process(l);
                r = _apR[a].Process(r);
            }
            buf[i] = buf[i] * dry + l * w;
            buf[i + 1] = buf[i + 1] * dry + r * w;
        }
    }

    private sealed class Comb
    {
        private readonly float[] _b;
        private int _p;
        private float _store;
        public Comb(int n) => _b = new float[Math.Max(1, n)];
        public float Process(float input, float feedback, float damp)
        {
            float o = _b[_p];
            _store = o * (1 - damp) + _store * damp;
            _b[_p] = input + _store * feedback;
            if (++_p >= _b.Length) _p = 0;
            return o;
        }
    }

    private sealed class Allpass
    {
        private readonly float[] _b;
        private int _p;
        public Allpass(int n) => _b = new float[Math.Max(1, n)];
        public float Process(float input)
        {
            float bo = _b[_p];
            float o = -input + bo;
            _b[_p] = input + bo * 0.5f;
            if (++_p >= _b.Length) _p = 0;
            return o;
        }
    }
}
